using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IC2.Server.Agents;

internal sealed class AgentRunner(
    AgentOptions options,
    IAgentProvider provider,
    SeatConnection seat,
    Redactor redactor,
    TextWriter output,
    TextWriter error)
{
    private const int PerReplyTokens = 4096;

    private const int StalledLimit = 3;

    private const string Turn = "turn";

    private const string Battle = "battle";

    private const string NotAnObject = """{"code":"invalid_arguments","message":"The arguments are not a JSON object."}""";

    private readonly Stopwatch waited = new();

    private IReadOnlyList<ToolDefinition> tools = [];

    private string primer = string.Empty;

    public async Task<int> RunAsync()
    {
        var stalled = 0;
        try
        {
            tools = await seat.ToolsAsync();
            primer = (await seat.PrimerAsync(options.Campaign)).TrimEnd();
            waited.Restart();
            while (true)
            {
                var status = await StatusAsync();
                if (status is null)
                {
                    await SayAsync(error, "get_status did not answer with a status; nothing was played.");
                    return AgentCommand.Failed;
                }

                var nation = Transcript.Text(status["you"], "nationId");
                var campaign = Transcript.Text(status, "campaignId");
                if (campaign != options.Campaign || nation != options.Seat)
                {
                    await SayAsync(error, $"The seat token is for {nation} in campaign {campaign}, not for {options.Seat} in campaign {options.Campaign}; nothing was played.");
                    return AgentCommand.Usage;
                }

                var seats = status["seats"] as JsonArray;
                if (Transcript.Flag(status, "isGameOver")
                    || seats?.Any(entry => Transcript.Text(entry, "nationId") == options.Seat && Transcript.Flag(entry, "fallen")) == true)
                {
                    await SayAsync(error, "The campaign, or this seat's part in it, is over.");
                    return 0;
                }

                var kind = await KindAsync(status);
                if (kind is null)
                {
                    if (waited.Elapsed.TotalSeconds >= options.WaitSeconds)
                    {
                        await SayAsync(error, $"The turn did not come within --wait {options.WaitSeconds} seconds.");
                        return AgentCommand.Failed;
                    }

                    var remaining = (int)Math.Clamp(options.WaitSeconds - waited.Elapsed.TotalSeconds, 1, 55);
                    if ((await seat.CallAsync("await_turn", new JsonObject { ["seconds"] = remaining })).IsError)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                    }

                    continue;
                }

                var move = await PlayAsync(new Move(status["calendar"]?["turnIndex"]?.GetValue<int>() ?? 0, kind, DateTimeOffset.UtcNow));
                waited.Restart();
                stalled = move.Accepted || move.Paused ? 0 : stalled + 1;
                if (stalled >= StalledLimit)
                {
                    await SayAsync(error, $"The model ended {stalled} moves in a row without an order the host accepted; stopping, and the turn is left un-ended.");
                    return AgentCommand.Failed;
                }

                if (!move.Accepted)
                {
                    await seat.CallAsync("await_turn", new JsonObject { ["seconds"] = move.Paused ? 55 : 5 });
                }
            }
        }
        catch (ProviderFailure failure)
        {
            await SayAsync(error, $"The provider failed and the turn is left un-ended: {failure.Message}");
            return AgentCommand.Failed;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            await SayAsync(error, $"The connection failed and the turn is left un-ended: {failure.Message}");
            return AgentCommand.Failed;
        }
    }

    private async Task<string?> KindAsync(JsonNode status)
    {
        if (Transcript.Flag(status, "battleOpen"))
        {
            return IsMine(await BoardAsync()) ? Battle : null;
        }

        if (Transcript.Text(status, "activeNationId") == options.Seat)
        {
            var gate = await seat.CallAsync("await_turn", new JsonObject { ["seconds"] = 5 });
            return Transcript.Text(Transcript.Node(gate.Text), "state") == "active" ? Turn : null;
        }

        return null;
    }

    private async Task<JsonNode?> BoardAsync()
    {
        var answer = await seat.CallAsync("get_battle", null);
        var board = answer.IsError ? null : Transcript.Node(answer.Text);
        return Transcript.Flag(board, "open") ? board : null;
    }

    private bool IsMine(JsonNode? board) => board is not null && Transcript.Text(board, "sideToMove") == options.Seat;

    private async Task<Outcome> PlayAsync(Move move)
    {
        var turn = move.Kind == Turn;
        var rules = Rules(turn);
        var opening = turn
            ? $"Turn {move.Turn} has started and it is your move. Call get_status first."
            : "It is your side's move in the open battle. Call get_battle first.";
        var transcript = new Transcript(new JsonObject
        {
            ["campaign"] = options.Campaign,
            ["seat"] = options.Seat,
            ["turn"] = move.Turn,
            ["kind"] = move.Kind,
            ["startedUtc"] = move.StartedUtc,
            ["provider"] = options.Provider,
            ["model"] = options.Model,
            ["budget"] = new JsonObject { ["toolCalls"] = options.ToolCalls, ["tokens"] = options.Tokens },
            ["systemPrompt"] = rules,
            ["opening"] = opening,
        });
        var file = Path.Combine(
            options.DataDirectory,
            options.Campaign,
            options.Seat,
            $"{move.Kind}-{move.Turn}-{move.StartedUtc.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        transcript.Save(file, redactor);

        var conversation = new List<Exchange> { new Exchange.Rules(rules), new Exchange.Prompt(opening) };
        var halfRound = turn ? null : Transcript.Text(await BoardAsync(), "halfRound");
        string? stop = null;
        string? failure = null;
        var ended = false;
        var over = false;
        var boardEnded = false;
        var round = 0;
        try
        {
            while (stop is null)
            {
                if (transcript.ToolCalls >= options.ToolCalls)
                {
                    stop = "tool_budget";
                }
                else if (transcript.Tokens >= options.Tokens)
                {
                    stop = "token_budget";
                }
                else
                {
                    var limit = Math.Min(PerReplyTokens, Math.Max(256, options.Tokens - transcript.Tokens));
                    var reply = await provider.AskAsync(conversation, tools, limit, CancellationToken.None);
                    conversation.Add(new Exchange.Answer(reply.Text, reply.Calls));
                    transcript.Round(++round, reply);
                    transcript.Save(file, redactor);
                    if (reply.Calls.Count == 0)
                    {
                        stop = "final_answer";
                    }

                    foreach (var call in reply.Calls)
                    {
                        if (transcript.ToolCalls >= options.ToolCalls)
                        {
                            stop = "tool_budget";
                            break;
                        }

                        var arguments = Arguments(call);
                        ToolAnswer answer;
                        if (arguments is null)
                        {
                            answer = new ToolAnswer(NotAnObject, true);
                        }
                        else
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(250));
                            answer = await seat.CallAsync(call.Tool, Redacted(arguments));
                        }

                        conversation.Add(new Exchange.Result(call.Id, call.Tool, answer.Text, answer.IsError));
                        await SayAsync(output, redactor.Clean(transcript.Call(Transcript.Model, call, answer).ToJsonString()));
                        transcript.Save(file, redactor);

                        if (turn && call.Tool == "end_turn")
                        {
                            ended = Accepted(answer);
                            stop = ended ? "end_turn" : null;
                        }
                        else if (!turn && call.Tool == "battle_order")
                        {
                            boardEnded = Accepted(answer) && Transcript.Text(arguments, "action") == "end";
                            var board = await BoardAsync();
                            if (!IsMine(board))
                            {
                                over = true;
                                stop = "move_over";
                            }
                            else if (Transcript.Text(board, "halfRound") != halfRound)
                            {
                                (halfRound, boardEnded) = (Transcript.Text(board, "halfRound"), false);
                            }
                        }
                    }
                }
            }
        }
        catch (ProviderFailure providerFailure)
        {
            (stop, failure) = ("provider_error", providerFailure.Message);
        }

        if (stop != "provider_error")
        {
            var key = $"agent:{move.StartedUtc.ToUnixTimeMilliseconds()}:end";
            if (turn && !ended)
            {
                var arguments = new JsonObject { ["request_id"] = key };
                var answer = await seat.CallAsync("end_turn", arguments);
                transcript.Call(Transcript.Runner, new ModelCall(Transcript.Runner, "end_turn", arguments.ToJsonString()), answer);
                ended = Accepted(answer);
            }
            else if (!turn && !over && !boardEnded)
            {
                var arguments = new JsonObject { ["action"] = "end", ["request_id"] = key };
                var answer = await seat.CallAsync("battle_order", arguments);
                transcript.Call(Transcript.Runner, new ModelCall(Transcript.Runner, "battle_order", arguments.ToJsonString()), answer);
            }
        }

        var turnEndedBy = turn ? (ended ? (stop == "end_turn" ? Transcript.Model : Transcript.Runner) : null) : null;
        transcript.Finish(stop!, turnEndedBy, failure);
        transcript.Save(file, redactor);
        await SayAsync(output, redactor.Clean(new JsonObject
        {
            ["turn"] = move.Turn,
            ["kind"] = move.Kind,
            ["ended"] = stop,
            ["turnEndedBy"] = turnEndedBy,
            ["toolCalls"] = transcript.ToolCalls,
            ["tokens"] = transcript.Tokens,
            ["transcript"] = file,
            ["failure"] = failure,
        }.ToJsonString()));
        if (stop == "provider_error")
        {
            throw new ProviderFailure(failure!, transient: false);
        }

        return new Outcome(transcript.Accepted, transcript.Paused);
    }

    private string Rules(bool turn)
    {
        var scope = turn ? "one turn of yours" : "one move of yours in an open battle";
        var finish = turn
            ? "Finish the turn with end_turn. If you answer with text and no tool call, the turn is ended for you."
            : "Give board orders with battle_order, one at a time, and finish your move with battle_order and the action end. If you answer with text and no tool call, the runner ends the move for you.";
        var spent = turn ? "the turn is ended for you" : "the runner ends the move for you";
        return $"""
            {primer}

            ## This session

            You are {options.Seat} in campaign {options.Campaign}, and this conversation is {scope}. Every tool result comes back as the next message.
            {finish}
            You have at most {options.ToolCalls} tool calls and {options.Tokens} tokens here. When either runs out, {spent}.

            """;
    }

    private async Task<JsonNode?> StatusAsync()
    {
        var answer = await seat.CallAsync("get_status", null);
        return answer.IsError ? null : Transcript.Node(answer.Text);
    }

    private static JsonObject? Arguments(ModelCall call)
    {
        try
        {
            return JsonNode.Parse(call.Arguments) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private JsonObject Redacted(JsonObject arguments) =>
        JsonNode.Parse(redactor.Clean(arguments.ToJsonString()))!.AsObject();

    private static bool Accepted(ToolAnswer answer) => !answer.IsError && Transcript.Flag(Transcript.Node(answer.Text), "accepted");

    private async Task SayAsync(TextWriter writer, string line)
    {
        await writer.WriteLineAsync(line);
        await writer.FlushAsync();
    }

    private readonly record struct Move(int Turn, string Kind, DateTimeOffset StartedUtc);

    private sealed record Outcome(bool Accepted, bool Paused);
}
