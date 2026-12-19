using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace IC2.Server.Agents;

internal sealed record ToolAnswer(string Text, bool IsError);

internal sealed class SeatConnection(McpClient client)
{
    public static HttpClientTransport Transport(string url, string token) =>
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

    public async Task<IReadOnlyList<ToolDefinition>> ToolsAsync()
    {
        var listed = await client.ListToolsAsync(new ListToolsRequestParams(), CancellationToken.None);
        return listed.Tools
            .Select(tool => new ToolDefinition(tool.Name, tool.Description ?? string.Empty, JsonNode.Parse(tool.InputSchema.GetRawText())!.AsObject()))
            .ToArray();
    }

    public async Task<string> PrimerAsync(string campaignId)
    {
        var result = await client.ReadResourceAsync(new ReadResourceRequestParams { Uri = $"ic2://campaign/{campaignId}/primer" }, CancellationToken.None);
        return result.Contents.OfType<TextResourceContents>().Select(content => content.Text).SingleOrDefault()
            ?? throw new InvalidOperationException("The host offers no primer resource.");
    }

    public async Task<ToolAnswer> CallAsync(string tool, JsonObject? arguments)
    {
        var given = new Dictionary<string, object?>();
        foreach (var (name, value) in arguments ?? new JsonObject())
        {
            given[name] = value?.DeepClone();
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var result = await client.CallToolAsync(tool, given, null, null, CancellationToken.None);
                var text = result.StructuredContent is { } structured ? structured.GetRawText()
                    : string.Join("\n", result.Content?.OfType<TextContentBlock>().Select(block => block.Text) ?? []);
                return new ToolAnswer(text.Length == 0 ? "null" : text, result.IsError == true);
            }
            catch (Exception failure) when (attempt < 5 && failure.Message.Contains("429", StringComparison.Ordinal))
            {
                await Task.Delay(TimeSpan.FromSeconds(1.2));
            }
        }
    }
}
