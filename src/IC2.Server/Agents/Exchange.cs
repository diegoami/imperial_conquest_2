using System.Text.Json.Nodes;

namespace IC2.Server.Agents;

internal sealed record ToolDefinition(string Name, string Description, JsonObject Schema);

internal sealed record ModelCall(string Id, string Tool, string Arguments);

internal sealed record ProviderReply(string? Text, IReadOnlyList<ModelCall> Calls, int InputTokens, int OutputTokens);

internal abstract record Exchange
{
    public sealed record Rules(string Text) : Exchange;

    public sealed record Prompt(string Text) : Exchange;

    public sealed record Answer(string? Text, IReadOnlyList<ModelCall> Calls) : Exchange;

    public sealed record Result(string CallId, string Tool, string Content, bool IsError) : Exchange;
}

internal interface IAgentProvider
{
    Task<ProviderReply> AskAsync(
        IReadOnlyList<Exchange> conversation,
        IReadOnlyList<ToolDefinition> tools,
        int maxTokens,
        CancellationToken cancellationToken);
}

internal sealed class ProviderFailure(string message, bool transient, TimeSpan? retryAfter = null) : Exception(message)
{
    public bool Transient { get; } = transient;

    public TimeSpan? RetryAfter { get; } = retryAfter;
}
