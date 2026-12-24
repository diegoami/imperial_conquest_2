using System.Text.Json.Nodes;
using IC2.Server.Tests.Mcp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace IC2.Server.Tests.Agents;

internal sealed class FakeProvider : IAsyncDisposable
{
    public const string OpenAi = "openai";

    public const string Anthropic = "anthropic-compatible";

    private readonly WebApplication app;

    private readonly object gate = new();

    private readonly List<Request> requests = [];

    private int conversations;

    private FakeProvider(WebApplication app, string url)
    {
        this.app = app;
        Url = url;
    }

    public string Url { get; }

    public string Wire { get; set; } = OpenAi;

    public (int Input, int Output) Usage { get; set; } = (100, 10);

    public string BaseUrl => Wire == OpenAi ? Url + "/v1" : Url;

    public Func<Request, Response> Answer { get; set; } = _ => new(500, """{"error":{"message":"nothing is scripted"}}""");

    public IReadOnlyList<Request> Requests
    {
        get
        {
            lock (gate)
            {
                return requests.ToArray();
            }
        }
    }

    public sealed record Request(int Conversation, int Round, string Path, JsonNode Body, IReadOnlyDictionary<string, string> Headers);

    public sealed record Response(int Status, string Body);

    public static async Task<FakeProvider> StartAsync()
    {
        var url = $"http://127.0.0.1:{McpProcesses.FreePort()}";
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);
        var app = builder.Build();
        var provider = new FakeProvider(app, url);
        app.MapPost("/v1/chat/completions", (Delegate)provider.AnswerAsync);
        app.MapPost("/v1/messages", (Delegate)provider.AnswerAsync);
        await app.StartAsync();
        return provider;
    }

    public Response Text(string text) => new(200, Wire == OpenAi
        ? new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = text } }),
            ["usage"] = UsageNode,
        }.ToJsonString()
        : new JsonObject
        {
            ["type"] = "message",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["stop_reason"] = "end_turn",
            ["usage"] = UsageNode,
        }.ToJsonString());

    public Response Call(params (string Tool, string Arguments)[] calls)
    {
        var blocks = new JsonArray();
        for (var index = 0; index < calls.Length; index++)
        {
            var (tool, arguments) = calls[index];
            var id = $"{(Wire == OpenAi ? "call" : "toolu")}_{index}";
            blocks.Add(Wire == OpenAi
                ? new JsonObject { ["id"] = id, ["type"] = "function", ["function"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments } }
                : new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = tool, ["input"] = JsonNode.Parse(arguments) });
        }

        return new(200, Wire == OpenAi
            ? new JsonObject
            {
                ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["tool_calls"] = blocks } }),
                ["usage"] = UsageNode,
            }.ToJsonString()
            : new JsonObject
            {
                ["type"] = "message",
                ["content"] = blocks,
                ["stop_reason"] = "tool_use",
                ["usage"] = UsageNode,
            }.ToJsonString());
    }

    private JsonObject UsageNode => Wire == OpenAi
        ? new JsonObject { ["prompt_tokens"] = Usage.Input, ["completion_tokens"] = Usage.Output }
        : new JsonObject { ["input_tokens"] = Usage.Input, ["output_tokens"] = Usage.Output };

    public Response Failure(int status, string message) => new(status, Wire == OpenAi
        ? new JsonObject { ["error"] = new JsonObject { ["message"] = message } }.ToJsonString()
        : new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["type"] = "invalid_request_error", ["message"] = message } }.ToJsonString());

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }

    private async Task<IResult> AnswerAsync(HttpContext context)
    {
        string text;
        using (var reader = new StreamReader(context.Request.Body))
        {
            text = await reader.ReadToEndAsync();
        }

        Response response;
        lock (gate)
        {
            var body = JsonNode.Parse(text)!.AsObject();
            var answered = body["messages"]!.AsArray().Count(message => message?["role"]?.GetValue<string>() == "assistant");
            if (answered == 0)
            {
                conversations++;
            }

            var request = new Request(conversations, answered + 1, context.Request.Path.Value ?? string.Empty, body.DeepClone(),
                context.Request.Headers.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal));
            requests.Add(request);
            response = Answer(request);
        }

        return Results.Content(response.Body, "application/json", statusCode: response.Status);
    }
}
