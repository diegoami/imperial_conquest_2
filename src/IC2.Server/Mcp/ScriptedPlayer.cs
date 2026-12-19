using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace IC2.Server.Mcp;

public sealed record PlayerOptions(string Url, string Token, string ScriptPath, int WaitSeconds);

public sealed record ScriptedTurn(int? Turn, IReadOnlyList<(string Tool, JsonObject Arguments)> Orders);

public static class ScriptedPlayer
{
    public const int ConnectionLost = 1;

    public static PlayerOptions Parse(string[] args, string? environmentToken)
    {
        string? url = null;
        string? token = null;
        string? script = null;
        var wait = 600;
        for (var index = 0; index < args.Length; index++)
        {
            string Next() => index + 1 < args.Length ? args[++index] : throw new ArgumentException($"'{args[index]}' needs a value.");

            switch (args[index])
            {
                case "--url":
                    url = Next();
                    break;
                case "--token":
                    token = Next();
                    break;
                case "--script":
                    script = Next();
                    break;
                case "--wait":
                    wait = int.TryParse(Next(), out var seconds) && seconds is >= 1 and <= 86_400 ? seconds
                        : throw new ArgumentException("--wait is a number of seconds from 1 to 86400.");
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{args[index]}'.");
            }
        }

        var secret = token ?? environmentToken;
        return new PlayerOptions(
            url is not null && Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "http" or "https"
                ? url.TrimEnd('/')
                : throw new ArgumentException("--url <address of the host's /mcp> is required."),
            secret is { Length: > 0 } ? secret : throw new ArgumentException($"--token or the {McpApi.SeatTokenVariable} environment variable is required."),
            script is not null && File.Exists(script) ? script : throw new ArgumentException("--script <a JSON-lines file that exists> is required."),
            wait);
    }

    public static async Task<IReadOnlyList<ScriptedTurn>> ReadScript(TextReader reader)
    {
        var turns = new List<ScriptedTurn>();
        var number = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            number++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonObject? entry;
            try
            {
                entry = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException)
            {
                entry = null;
            }

            if (entry is null)
            {
                throw new ArgumentException($"Script line {number} is not a JSON object.");
            }

            int? turn = entry["turn"] is JsonValue asked && asked.TryGetValue(out string? star) && star == "*" ? null
                : entry["turn"] is JsonValue battle && battle.TryGetValue(out string? board) && board == "battle" ? Battle
                : entry["turn"] is JsonValue counted && counted.TryGetValue(out int index) ? index
                : throw new ArgumentException($"Script line {number}: 'turn' is a number, the calendar's turn index, \"*\" or \"battle\".");
            turns.Add(new ScriptedTurn(turn, Orders(entry["orders"], number)));
        }

        return turns;
    }

    public static async Task<int> RunAsync(PlayerOptions options, TextReader script, TextWriter output, TextWriter error)
    {
        IReadOnlyList<ScriptedTurn> turns;
        try
        {
            turns = await ReadScript(script);
        }
        catch (ArgumentException refused)
        {
            await error.WriteLineAsync(refused.Message);
            return 2;
        }

        McpClient client;
        try
        {
            client = await McpClient.CreateAsync(Transport(options.Url, options.Token), new McpClientOptions(), loggerFactory: null, CancellationToken.None);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            await error.WriteLineAsync($"Cannot reach the host at {options.Url}: {failure.Message}");
            return ConnectionLost;
        }

        await using (client)
        {
            return await PlayAsync(options, turns, client, output, error);
        }
    }

    private const int Battle = int.MinValue;

    private static async Task<int> PlayAsync(PlayerOptions options, IReadOnlyList<ScriptedTurn> turns, McpClient client, TextWriter output, TextWriter error)
    {
        var pacer = new Pacer();
        var waited = Stopwatch.StartNew();
        var round = -1;
        var next = 0;
        var ended = false;
        var fight = new BattleProgress();
        try
        {
            while (true)
            {
                if (await CallAsync(client, pacer, "get_status", null, output) is not { } status)
                {
                    await error.WriteLineAsync("get_status did not answer with a status; nothing was played.");
                    return ConnectionLost;
                }

                var me = status.GetProperty("you").GetProperty("nationId").GetString()!;
                if (status.GetProperty("isGameOver").GetBoolean() || status.GetProperty("seats").EnumerateArray().Any(seat => seat.GetProperty("nationId").GetString() == me && seat.GetProperty("fallen").GetBoolean()))
                {
                    await error.WriteLineAsync("The campaign, or this seat's part in it, is over.");
                    return 0;
                }

                var turn = status.GetProperty("calendar").GetProperty("turnIndex").GetInt32();
                var orders = turns.FirstOrDefault(entry => entry.Turn == turn)?.Orders ?? turns.FirstOrDefault(entry => entry.Turn is null)?.Orders;
                if (orders is null)
                {
                    await error.WriteLineAsync($"The script has nothing for turn {turn}; stopping.");
                    return 0;
                }

                var remaining = TimeSpan.FromSeconds(options.WaitSeconds) - waited.Elapsed;
                var mine = status.GetProperty("activeNationId").GetString() == me;
                if (status.GetProperty("battleOpen").GetBoolean())
                {
                    var battle = await CallAsync(client, pacer, "get_battle", null, output);
                    if (battle is { } view && view.GetProperty("open").GetBoolean() && view.GetProperty("sideToMove").GetString() == me)
                    {
                        await FightAsync(turns, client, pacer, output, turn, fight);
                        continue;
                    }

                    mine = false;
                }
                else
                {
                    fight.InBattle = false;
                }

                if (!mine)
                {
                    if (remaining <= TimeSpan.Zero)
                    {
                        await error.WriteLineAsync($"The turn did not come within --wait {options.WaitSeconds} seconds.");
                        return ConnectionLost;
                    }

                    if (await CallAsync(client, pacer, "await_turn", new JsonObject { ["seconds"] = (int)Math.Clamp(remaining.TotalSeconds, 1, 55) }, output) is null)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                    }

                    continue;
                }

                if (round != turn)
                {
                    (round, next, ended) = (turn, 0, false);
                }

                if (next >= orders.Count)
                {
                    if (ended)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                        continue;
                    }

                    await CallAsync(client, pacer, "end_turn", new JsonObject { ["request_id"] = $"{turn}:end" }, output, turn);
                    ended = true;
                    continue;
                }

                var (tool, arguments) = orders[next];
                arguments["request_id"] ??= $"{turn}:{next}";
                next++;
                await Task.Delay(TimeSpan.FromMilliseconds(250));
                await CallAsync(client, pacer, tool, arguments, output, turn);
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            await error.WriteLineAsync($"The connection failed and the turn is left un-ended: {failure.Message}");
            return ConnectionLost;
        }
    }

    private static async Task FightAsync(
        IReadOnlyList<ScriptedTurn> turns, McpClient client, Pacer pacer, TextWriter output, int turn, BattleProgress fight)
    {
        if (!fight.InBattle)
        {
            fight.Fought = 0;
            fight.InBattle = true;
        }


        var script = turns.FirstOrDefault(entry => entry.Turn == Battle)?.Orders ?? [];
        var acted = false;
        while (fight.Fought < script.Count)
        {
            var (tool, arguments) = script[fight.Fought];
            arguments["request_id"] ??= $"battle:{fight.Fought}";
            fight.Fought++;
            acted = true;
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            await CallAsync(client, pacer, tool, arguments, output, turn);
            if (arguments["action"]?.GetValue<string>() == "end")
            {
                break;
            }
        }

        if (!acted)
        {
            await CallAsync(client, pacer, "battle_order", new JsonObject { ["action"] = "end", ["request_id"] = $"battle:{fight.Fought++}" }, output, turn);
        }
    }

    private static IReadOnlyList<(string Tool, JsonObject Arguments)> Orders(JsonNode? node, int number)
    {
        if (node is not JsonArray orders)
        {
            throw new ArgumentException($"Script line {number}: 'orders' is a list of {{ \"tool\": ..., \"arguments\": {{}} }}.");
        }

        return orders.Select(order => order as JsonObject ?? throw new ArgumentException($"Script line {number}: each order is an object."))
            .Select(order => (
                order["tool"]?.GetValue<string>() ?? throw new ArgumentException($"Script line {number}: each order names a 'tool'."),
                (JsonObject)(order["arguments"] as JsonObject ?? new JsonObject()).DeepClone()))
            .ToArray();
    }

    private static async Task<JsonElement?> CallAsync(
        McpClient client, Pacer pacer, string tool, JsonObject? arguments, TextWriter output, int? turn = null)
    {
        var given = new Dictionary<string, object?>();
        foreach (var (name, value) in arguments ?? new JsonObject())
        {
            given[name] = value?.DeepClone();
        }

        CallToolResult result;
        for (var attempt = 0; ; attempt++)
        {
            await pacer.WaitAsync();
            try
            {
                result = await client.CallToolAsync(tool, given, null, null, CancellationToken.None);
                break;
            }
            catch (Exception failure) when (attempt < 5 && failure.Message.Contains("429", StringComparison.Ordinal))
            {
                await Task.Delay(TimeSpan.FromSeconds(1.2));
            }
        }

        await output.WriteLineAsync(new JsonObject
        {
            ["turn"] = turn,
            ["tool"] = tool,
            ["arguments"] = arguments is null ? null : JsonNode.Parse(arguments.ToJsonString()),
            ["isError"] = result.IsError ?? false,
            ["result"] = result.StructuredContent is { } content ? JsonNode.Parse(content.GetRawText()) : null,
        }.ToJsonString());
        await output.FlushAsync();
        return result.IsError == true || result.StructuredContent is not { } structured ? null : structured;
    }

    private static HttpClientTransport Transport(string url, string token) =>
        new(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(url),
                AdditionalHeaders = new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = "Bearer " + token },
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            new HttpClient(),
            loggerFactory: null,
            ownsHttpClient: true);

    private sealed class BattleProgress
    {
        public int Fought;

        public bool InBattle;
    }

    private sealed class Pacer
    {
        private readonly Queue<DateTimeOffset> sent = new();

        public async Task WaitAsync()
        {
            while (true)
            {
                while (sent.TryPeek(out var oldest) && DateTimeOffset.UtcNow - oldest > TimeSpan.FromSeconds(15))
                {
                    sent.Dequeue();
                }

                if (sent.Count < 24)
                {
                    sent.Enqueue(DateTimeOffset.UtcNow);
                    return;
                }

                await Task.Delay(520);
            }
        }
    }
}
