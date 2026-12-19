using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using IC2.Server.Agents;
using Xunit;

namespace IC2.Server.Tests.Agents;

public sealed class ProviderTests
{
    private const string Key = "test-key-0123456789";

    private const string Base = "https://provider.invalid";

    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly ToolDefinition StatusTool = new(
        "get_status",
        "Your nation's status.",
        JsonNode.Parse("""{"type":"object","properties":{"x":{"type":"integer"}},"required":[],"additionalProperties":false}""")!.AsObject());

    [Fact]
    public async Task The_openai_provider_sends_the_conversation_and_the_tools_and_reads_the_answer()
    {
        var handler = new RecordingHandler((_, _) => Ok(
            """{"choices":[{"message":{"role":"assistant","content":"done","tool_calls":[{"id":"call_2","type":"function","function":{"name":"set_tax","arguments":"{\"rate\":20}"}}]}}],"usage":{"prompt_tokens":120,"completion_tokens":7}}"""));
        using var http = new HttpClient(handler);
        var provider = new OpenAiProvider(http, Base + "/v1", Key, "test-model", new Redactor(Key));

        var reply = await provider.AskAsync(Conversation(), [StatusTool], 4096, None);

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(("POST", "/v1/chat/completions", "Bearer " + Key), (sent.Method, sent.Uri.AbsolutePath, sent.Headers["Authorization"]));
        var body = JsonNode.Parse(sent.Body)!;
        Assert.Equal("test-model", body["model"]!.GetValue<string>());
        Assert.Equal("auto", body["tool_choice"]!.GetValue<string>());
        Assert.Equal(
            ["system", "user", "assistant", "tool"],
            body["messages"]!.AsArray().Select(message => message!["role"]!.GetValue<string>()));
        Assert.Equal("rules", body["messages"]![0]!["content"]!.GetValue<string>());
        Assert.Equal("go", body["messages"]![1]!["content"]!.GetValue<string>());
        Assert.Equal("looking", body["messages"]![2]!["content"]!.GetValue<string>());
        Assert.Equal("call_1", body["messages"]![2]!["tool_calls"]![0]!["id"]!.GetValue<string>());
        Assert.Equal("get_status", body["messages"]![2]!["tool_calls"]![0]!["function"]!["name"]!.GetValue<string>());
        Assert.Equal("{}", body["messages"]![2]!["tool_calls"]![0]!["function"]!["arguments"]!.GetValue<string>());
        Assert.Equal("call_1", body["messages"]![3]!["tool_call_id"]!.GetValue<string>());
        Assert.Equal("""{"you":1}""", body["messages"]![3]!["content"]!.GetValue<string>());
        var tool = body["tools"]![0]!;
        Assert.Equal("function", tool["type"]!.GetValue<string>());
        Assert.Equal(("get_status", "Your nation's status."), (tool["function"]!["name"]!.GetValue<string>(), tool["function"]!["description"]!.GetValue<string>()));
        Assert.Equal(StatusTool.Schema.ToJsonString(), tool["function"]!["parameters"]!.ToJsonString());

        Assert.Equal("done", reply.Text);
        Assert.Equal([new ModelCall("call_2", "set_tax", """{"rate":20}""")], reply.Calls);
        Assert.Equal((120, 7), (reply.InputTokens, reply.OutputTokens));
    }

    [Fact]
    public async Task The_anthropic_provider_sends_the_conversation_and_the_tools_and_reads_the_answer()
    {
        var handler = new RecordingHandler((_, _) => Ok(
            """{"id":"msg_1","type":"message","role":"assistant","content":[{"type":"text","text":"setting"},{"type":"tool_use","id":"toolu_1","name":"set_tax","input":{"rate":20}},{"type":"tool_use","id":"toolu_2","name":"end_turn","input":{}}],"stop_reason":"tool_use","usage":{"input_tokens":90,"output_tokens":12}}"""));
        using var http = new HttpClient(handler);
        var provider = new AnthropicProvider(http, Base, Key, "test-model", new Redactor(Key));

        var reply = await provider.AskAsync(Conversation(), [StatusTool], 1024, None);

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(("POST", "/v1/messages", Key, "2023-06-01"), (sent.Method, sent.Uri.AbsolutePath, sent.Headers["x-api-key"], sent.Headers["anthropic-version"]));
        var body = JsonNode.Parse(sent.Body)!;
        Assert.Equal("test-model", body["model"]!.GetValue<string>());
        Assert.Equal(1024, body["max_tokens"]!.GetValue<int>());
        Assert.Equal("rules", body["system"]!.GetValue<string>());
        Assert.Equal("auto", body["tool_choice"]!["type"]!.GetValue<string>());
        var messages = body["messages"]!.AsArray();
        Assert.Equal(["user", "assistant", "user"], messages.Select(message => message!["role"]!.GetValue<string>()));
        Assert.Equal("go", messages[0]!["content"]!.GetValue<string>());
        var answer = messages[1]!["content"]!.AsArray();
        Assert.Equal("looking", answer[0]!["text"]!.GetValue<string>());
        Assert.Equal(("tool_use", "call_1", "get_status"), (answer[1]!["type"]!.GetValue<string>(), answer[1]!["id"]!.GetValue<string>(), answer[1]!["name"]!.GetValue<string>()));
        Assert.Equal("{}", answer[1]!["input"]!.ToJsonString());
        var results = messages[2]!["content"]!.AsArray();
        Assert.Equal(("tool_result", "call_1", """{"you":1}""", false), (results[0]!["type"]!.GetValue<string>(), results[0]!["tool_use_id"]!.GetValue<string>(), results[0]!["content"]!.GetValue<string>(), results[0]!["is_error"]!.GetValue<bool>()));
        var tool = body["tools"]![0]!;
        Assert.Equal(("get_status", "Your nation's status."), (tool["name"]!.GetValue<string>(), tool["description"]!.GetValue<string>()));
        Assert.Equal(StatusTool.Schema.ToJsonString(), tool["input_schema"]!.ToJsonString());

        Assert.Equal("setting", reply.Text);
        Assert.Equal([new ModelCall("toolu_1", "set_tax", """{"rate":20}"""), new ModelCall("toolu_2", "end_turn", "{}")], reply.Calls);
        Assert.Equal((90, 12), (reply.InputTokens, reply.OutputTokens));
    }

    [Fact]
    public async Task A_transient_failure_is_retried_a_fatal_one_is_not_and_no_message_carries_the_key()
    {
        var key = "sk-" + Guid.NewGuid().ToString("N");
        var attempts = 0;
        var flaky = new RecordingHandler((_, _) => ++attempts switch
        {
            1 => Reply(500, "the server saw the key " + key),
            2 => Ok("not json at all"),
            _ => Ok("""{"choices":[{"message":{"role":"assistant","content":"ok"}}],"usage":{}}"""),
        });
        using var http = new HttpClient(flaky);
        var provider = new OpenAiProvider(http, Base + "/v1", key, "test-model", new Redactor(key)) { Backoff = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)] };

        var reply = await provider.AskAsync(Conversation(), [], 4096, None);

        Assert.Equal("ok", reply.Text);
        Assert.Equal(3, attempts);

        var denied = new RecordingHandler((_, _) => Reply(401, "Incorrect API key provided: " + key));
        using var refusing = new HttpClient(denied);
        var failure = await Assert.ThrowsAsync<ProviderFailure>(
            () => new OpenAiProvider(refusing, Base + "/v1", key, "test-model", new Redactor(key)).AskAsync(Conversation(), [], 4096, None));

        Assert.Single(denied.Sent);
        Assert.False(failure.Transient);
        Assert.Contains("401", failure.Message, StringComparison.Ordinal);
        Assert.Contains(Redactor.Mark, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(key, failure.Message, StringComparison.Ordinal);

        var crowded = new RecordingHandler((_, _) => Reply(429, "slow down"));
        using var limited = new HttpClient(crowded);
        var retry = await Assert.ThrowsAsync<ProviderFailure>(
            () => new AnthropicProvider(limited, Base, key, "test-model", new Redactor(key))
            {
                Backoff = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)],
            }.AskAsync(Conversation(), [], 4096, None));

        Assert.True(retry.Transient);
        Assert.Equal(3, crowded.Sent.Count);

        var shapeless = new RecordingHandler((_, _) => Ok("""{"object":"chat.completion"}"""));
        using var odd = new HttpClient(shapeless);
        var shape = await Assert.ThrowsAsync<ProviderFailure>(
            () => new OpenAiProvider(odd, Base + "/v1", key, "test-model", new Redactor(key)).AskAsync(Conversation(), [], 4096, None));

        Assert.False(shape.Transient);
        Assert.Single(shapeless.Sent);

        var listing = new RecordingHandler((_, _) => Ok("[1,2]"));
        using var listed = new HttpClient(listing);
        Assert.True((await Assert.ThrowsAsync<ProviderFailure>(
            () => new OpenAiProvider(listed, Base + "/v1", key, "test-model", new Redactor(key))
            {
                Backoff = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)],
            }.AskAsync(Conversation(), [], 4096, None))).Transient);
        Assert.Equal(3, listing.Sent.Count);

        var crooked = new RecordingHandler((_, _) => Ok("""{"choices":{"message":{}}}"""));
        using var bent = new HttpClient(crooked);
        Assert.False((await Assert.ThrowsAsync<ProviderFailure>(
            () => new OpenAiProvider(bent, Base + "/v1", key, "test-model", new Redactor(key)).AskAsync(Conversation(), [], 4096, None))).Transient);
        Assert.Single(crooked.Sent);

        var reported = new RecordingHandler((_, _) => Ok("""{"type":"error","error":{"type":"overloaded_error","message":"busy"}}"""));
        using var busy = new HttpClient(reported);
        Assert.True((await Assert.ThrowsAsync<ProviderFailure>(
            () => new AnthropicProvider(busy, Base, key, "test-model", new Redactor(key))
            {
                Backoff = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)],
            }.AskAsync(Conversation(), [], 4096, None))).Transient);
        Assert.Equal(3, reported.Sent.Count);
    }

    [Fact]
    public void The_redactor_removes_a_secret_in_its_plain_and_its_json_escaped_form()
    {
        var redactor = new Redactor("sk-plain", "quote\"and\\slash", string.Empty);

        Assert.Equal($"a {Redactor.Mark} b {Redactor.Mark} c", redactor.Clean("""a sk-plain b quote"and\slash c"""));
        Assert.Equal($"x {Redactor.Mark} y", redactor.Clean("""x quote\"and\\slash y"""));
        Assert.Equal("nothing here", redactor.Clean("nothing here"));
    }

    private static List<Exchange> Conversation() =>
    [
        new Exchange.Rules("rules"),
        new Exchange.Prompt("go"),
        new Exchange.Answer("looking", [new ModelCall("call_1", "get_status", "{}")]),
        new Exchange.Result("call_1", "get_status", """{"you":1}""", false),
    ];

    private static HttpResponseMessage Ok(string body) => Reply(200, body);

    private static HttpResponseMessage Reply(int status, string body) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class RecordingHandler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<SentRequest> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var headers = request.Headers.ToDictionary(pair => pair.Key, pair => string.Join(",", pair.Value), StringComparer.Ordinal);
            var sent = new SentRequest(request.Method.Method, request.RequestUri!, headers, body);
            lock (Sent)
            {
                Sent.Add(sent);
            }

            return answer(request, body);
        }
    }

    private sealed record SentRequest(string Method, Uri Uri, Dictionary<string, string> Headers, string Body);
}
