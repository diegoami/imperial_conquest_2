using System.Text.Json;
using System.Text.Json.Nodes;

namespace IC2.Server.Agents;

internal sealed class Transcript
{
    public const string Model = "model";

    public const string Runner = "runner";

    private readonly JsonObject document;

    private readonly JsonArray steps = [];

    public Transcript(JsonObject header)
    {
        document = header;
        document["steps"] = steps;
    }

    public int ToolCalls { get; private set; }

    public int Tokens { get; private set; }

    public bool Accepted { get; private set; }

    public bool Paused { get; private set; }

    public void Round(int number, ProviderReply reply)
    {
        Tokens += reply.InputTokens + reply.OutputTokens;
        steps.Add(new JsonObject
        {
            ["round"] = number,
            ["inputTokens"] = reply.InputTokens,
            ["outputTokens"] = reply.OutputTokens,
            ["text"] = reply.Text,
            ["calls"] = new JsonArray(reply.Calls.Select(call => (JsonNode?)new JsonObject
            {
                ["id"] = call.Id,
                ["tool"] = call.Tool,
                ["arguments"] = Node(call.Arguments),
            }).ToArray()),
        });
    }

    public JsonObject Call(string by, ModelCall call, ToolAnswer answer)
    {
        if (by != Runner)
        {
            ToolCalls++;
        }

        var result = Node(answer.Text);
        if (!answer.IsError && Flag(result, "accepted"))
        {
            Accepted = true;
        }
        if (Text(result, "code") == "campaign_paused")
        {
            Paused = true;
        }

        var step = new JsonObject
        {
            ["by"] = by,
            ["tool"] = call.Tool,
            ["arguments"] = Node(call.Arguments),
            ["isError"] = answer.IsError,
            ["result"] = result,
            ["atUtc"] = DateTimeOffset.UtcNow,
        };
        steps.Add(step);
        return step;
    }

    public void Finish(string ended, string? turnEndedBy, string? failure)
    {
        document["ended"] = ended;
        document["turnEndedBy"] = turnEndedBy;
        document["failure"] = failure;
        document["toolCalls"] = ToolCalls;
        document["tokens"] = Tokens;
        document["finishedUtc"] = DateTimeOffset.UtcNow;
    }

    public string Save(string file, Redactor redactor)
    {
        File.WriteAllText(file + ".tmp", redactor.Clean(document));
        File.Move(file + ".tmp", file, overwrite: true);
        return file;
    }

    public static JsonNode Node(string text)
    {
        try
        {
            return JsonNode.Parse(text) ?? JsonValue.Create(text)!;
        }
        catch (JsonException)
        {
            return JsonValue.Create(text)!;
        }
    }

    public static bool Flag(JsonNode? node, string name) =>
        node is JsonObject parent && parent[name] is JsonValue value && value.TryGetValue(out bool flag) && flag;

    public static string? Text(JsonNode? node, string name) =>
        node is JsonObject parent && parent[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
