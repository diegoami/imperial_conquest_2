using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IC2.Server.Agents;

internal abstract class HttpProvider(HttpClient http, string model, Redactor redactor) : IAgentProvider
{
    private const int Attempts = 3;

    private const int ExcerptLength = 600;

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public TimeSpan[] Backoff { get; set; } = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    protected string Model { get; } = model;

    protected Redactor Redactor { get; } = redactor;

    public async Task<ProviderReply> AskAsync(
        IReadOnlyList<Exchange> conversation,
        IReadOnlyList<ToolDefinition> tools,
        int maxTokens,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await SendAsync(Body(conversation, tools, maxTokens), cancellationToken);
            }
            catch (ProviderFailure failure) when (failure.Transient && attempt < Backoff.Length)
            {
                var backoff = Backoff[attempt];
                var wait = failure.RetryAfter is { } after && after > backoff ? (after < LongestWait ? after : LongestWait) : backoff;
                await Task.Delay(wait, cancellationToken);
            }
        }
    }

    protected abstract HttpRequestMessage Request(JsonObject body);

    protected abstract JsonObject Body(IReadOnlyList<Exchange> conversation, IReadOnlyList<ToolDefinition> tools, int maxTokens);

    protected abstract ProviderReply Read(JsonNode reply);

    protected static StringContent Content(JsonObject body) => new(body.ToJsonString(Json), Encoding.UTF8, "application/json");

    protected static JsonArray ToolList(IReadOnlyList<ToolDefinition> tools, Func<ToolDefinition, JsonObject> shape) =>
        new(tools.Select(tool => (JsonNode?)shape(tool)).ToArray());

    protected static int Count(JsonNode? node) => node is JsonValue value && value.TryGetValue(out int number) && number > 0 ? number : 0;

    protected static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    protected static string Excerpt(string text)
    {
        var line = string.Join(' ', text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Trim();
        return line.Length <= ExcerptLength ? line : line[..ExcerptLength] + "...";
    }

    private async Task<ProviderReply> SendAsync(JsonObject body, CancellationToken cancellationToken)
    {
        using var request = Request(body);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException failure)
        {
            throw new ProviderFailure(Redactor.Clean($"The provider could not be reached: {failure.Message}"), transient: true);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderFailure($"The provider did not answer within {http.Timeout.TotalSeconds:0} seconds.", transient: true);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            var status = (int)response.StatusCode;
            if (status is < 200 or >= 300)
            {
                throw new ProviderFailure(
                    Redactor.Clean($"The provider answered {status}: {Excerpt(text)}"),
                    status is 408 or 429 or >= 500,
                    response.Headers.RetryAfter?.Delta);
            }

            JsonNode? reply;
            try
            {
                reply = JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                throw new ProviderFailure(Redactor.Clean($"The provider's answer is not JSON: {Excerpt(text)}"), transient: true);
            }

            if (reply is not JsonObject)
            {
                throw new ProviderFailure(Redactor.Clean($"The provider's answer is not a JSON object: {Excerpt(text)}"), transient: true);
            }

            try
            {
                return Read(reply);
            }
            catch (ProviderFailure)
            {
                throw;
            }
            catch (Exception failure) when (failure is InvalidOperationException or FormatException or ArgumentException or InvalidCastException)
            {
                throw new ProviderFailure("The provider's answer has an unexpected shape.", transient: false);
            }
        }
    }
}

internal sealed class OpenAiProvider(HttpClient http, string baseUrl, string key, string model, Redactor redactor) : HttpProvider(http, model, redactor)
{
    public const string Name = "openai";

    private readonly Uri endpoint = new(baseUrl + "/chat/completions");

    protected override HttpRequestMessage Request(JsonObject body) =>
        new(HttpMethod.Post, endpoint)
        {
            Content = Content(body),
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", key) },
        };

    protected override JsonObject Body(IReadOnlyList<Exchange> conversation, IReadOnlyList<ToolDefinition> tools, int maxTokens)
    {
        var body = new JsonObject
        {
            ["model"] = Model,
            ["messages"] = new JsonArray(conversation.Select(item => (JsonNode?)Message(item)).ToArray()),
        };
        if (tools.Count > 0)
        {
            body["tools"] = ToolList(tools, tool => new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = tool.Name, ["description"] = tool.Description, ["parameters"] = tool.Schema.DeepClone() },
            });
            body["tool_choice"] = "auto";
        }

        return body;
    }

    protected override ProviderReply Read(JsonNode reply)
    {
        if (reply["choices"]?[0]?["message"] is not JsonObject message)
        {
            throw new ProviderFailure("The provider's answer has no message.", transient: false);
        }

        var calls = message["tool_calls"] as JsonArray;
        return new ProviderReply(
            Text(message["content"]),
            calls?.OfType<JsonObject>().Select((call, index) => new ModelCall(
                TextOf(call["id"]) is { Length: > 0 } id ? id : $"call_{index}",
                TextOf(call["function"]?["name"]) ?? string.Empty,
                TextOf(call["function"]?["arguments"]) is { Length: > 0 } arguments ? arguments : "{}")).ToArray() ?? [],
            Count(reply["usage"]?["prompt_tokens"]),
            Count(reply["usage"]?["completion_tokens"]));
    }

    private static JsonObject Message(Exchange item) => item switch
    {
        Exchange.Rules rules => new JsonObject { ["role"] = "system", ["content"] = rules.Text },
        Exchange.Prompt prompt => new JsonObject { ["role"] = "user", ["content"] = prompt.Text },
        Exchange.Answer answer => new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = answer.Text,
            ["tool_calls"] = answer.Calls.Count == 0 ? null : new JsonArray(answer.Calls.Select(call => (JsonNode?)new JsonObject
            {
                ["id"] = call.Id,
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = call.Tool, ["arguments"] = call.Arguments },
            }).ToArray()),
        },
        Exchange.Result result => new JsonObject { ["role"] = "tool", ["tool_call_id"] = result.CallId, ["content"] = result.Content },
        _ => throw new InvalidOperationException("The conversation holds an exchange of no known kind."),
    };

    private static string? Text(JsonNode? content) => content switch
    {
        JsonArray parts => string.Join("\n", parts.Select(part => TextOf(part?["text"]) ?? string.Empty).Where(part => part.Length > 0)) is { Length: > 0 } joined ? joined : null,
        JsonValue => TextOf(content),
        _ => null,
    };
}

internal sealed class AnthropicProvider(HttpClient http, string baseUrl, string key, string model, Redactor redactor) : HttpProvider(http, model, redactor)
{
    public const string Name = "anthropic-compatible";

    private const string Version = "2023-06-01";

    private readonly Uri endpoint = new(baseUrl + "/v1/messages");

    protected override HttpRequestMessage Request(JsonObject body) =>
        new(HttpMethod.Post, endpoint)
        {
            Content = Content(body),
            Headers = { { "x-api-key", key }, { "anthropic-version", Version } },
        };

    protected override JsonObject Body(IReadOnlyList<Exchange> conversation, IReadOnlyList<ToolDefinition> tools, int maxTokens)
    {
        var messages = new JsonArray();
        var system = string.Empty;
        JsonArray? results = null;
        void Flush()
        {
            if (results is { Count: > 0 })
            {
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = results });
                results = null;
            }
        }

        foreach (var item in conversation)
        {
            switch (item)
            {
                case Exchange.Rules rules:
                    system = rules.Text;
                    break;
                case Exchange.Prompt prompt:
                    Flush();
                    messages.Add(new JsonObject { ["role"] = "user", ["content"] = prompt.Text });
                    break;
                case Exchange.Answer answer:
                    Flush();
                    var content = new JsonArray();
                    if (answer.Text is { Length: > 0 } text)
                    {
                        content.Add(new JsonObject { ["type"] = "text", ["text"] = text });
                    }

                    foreach (var call in answer.Calls)
                    {
                        content.Add(new JsonObject { ["type"] = "tool_use", ["id"] = call.Id, ["name"] = call.Tool, ["input"] = Input(call.Arguments) });
                    }

                    if (content.Count > 0)
                    {
                        messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = content });
                    }

                    break;
                case Exchange.Result result:
                    results ??= new JsonArray();
                    results.Add(new JsonObject
                    {
                        ["type"] = "tool_result",
                        ["tool_use_id"] = result.CallId,
                        ["content"] = result.Content,
                        ["is_error"] = result.IsError,
                    });
                    break;
            }
        }

        Flush();

        var body = new JsonObject { ["model"] = Model, ["max_tokens"] = maxTokens, ["messages"] = messages };
        if (system.Length > 0)
        {
            body["system"] = system;
        }

        if (tools.Count > 0)
        {
            body["tools"] = ToolList(tools, tool => new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["input_schema"] = tool.Schema.DeepClone(),
            });
            body["tool_choice"] = new JsonObject { ["type"] = "auto" };
        }

        return body;
    }

    protected override ProviderReply Read(JsonNode reply)
    {
        if (TextOf(reply["type"]) == "error")
        {
            throw new ProviderFailure(Redactor.Clean("The provider reported an error: " + Excerpt(reply.ToJsonString())), transient: true);
        }

        if (reply["content"] is not JsonArray content)
        {
            throw new ProviderFailure("The provider's answer has no content.", transient: false);
        }

        var blocks = content.OfType<JsonObject>().ToArray();
        var text = string.Join("\n", blocks
            .Where(block => TextOf(block["type"]) == "text")
            .Select(block => TextOf(block["text"]) ?? string.Empty)
            .Where(part => part.Length > 0));
        return new ProviderReply(
            text.Length > 0 ? text : null,
            blocks.Where(block => TextOf(block["type"]) == "tool_use").Select((block, index) => new ModelCall(
                TextOf(block["id"]) is { Length: > 0 } id ? id : $"toolu_{index}",
                TextOf(block["name"]) ?? string.Empty,
                block["input"] switch
                {
                    JsonObject input => input.ToJsonString(),
                    JsonValue raw when raw.TryGetValue(out string? inline) => inline,
                    _ => "{}",
                })).ToArray(),
            Count(reply["usage"]?["input_tokens"]),
            Count(reply["usage"]?["output_tokens"]));
    }

    private static JsonObject Input(string arguments)
    {
        try
        {
            return JsonNode.Parse(arguments) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }
}
