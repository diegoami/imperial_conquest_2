using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IC2.Server.Mcp;

public sealed record ProxyOptions(string Url, string Token);

public static class McpStdioProxy
{
    public const string TokenVariable = McpApi.SeatTokenVariable;

    private const int HostUnreachable = -32000;

    public static ProxyOptions Parse(string[] args, string? environmentToken)
    {
        string? url = null;
        string? token = null;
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
                default:
                    throw new ArgumentException($"Unknown argument '{args[index]}'.");
            }
        }

        var secret = token ?? environmentToken;
        return new ProxyOptions(
            url is not null && Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "http" or "https"
                ? url.TrimEnd('/')
                : throw new ArgumentException("--url <address of the host's /mcp> is required."),
            secret is { Length: > 0 } ? secret : throw new ArgumentException($"--token or the {TokenVariable} environment variable is required."));
    }

    public static async Task<int> RunAsync(ProxyOptions options, TextReader input, TextWriter output, TextWriter error)
    {
        using var client = new HttpClient();
        string? session = null;
        string? protocol = null;
        while (await input.ReadLineAsync() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonObject? frame;
            try
            {
                frame = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException)
            {
                frame = null;
            }

            if (frame is null)
            {
                error.WriteLine("Dropped a line that is not a JSON-RPC message.");
                continue;
            }

            var isRequest = frame["id"] is not null && frame["method"] is not null;
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Url) { Content = new StringContent(line, Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            if (session is not null)
            {
                request.Headers.Add("Mcp-Session-Id", session);
            }

            if (protocol is not null)
            {
                request.Headers.Add("MCP-Protocol-Version", protocol);
            }

            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            }
            catch (HttpRequestException failure)
            {
                if (isRequest)
                {
                    await WriteAsync(output, Failure(frame, $"The proxy cannot reach the host at {options.Url}: {failure.Message}"));
                }

                continue;
            }

            using (response)
            {
                session ??= response.Headers.TryGetValues("Mcp-Session-Id", out var sessions) ? sessions.FirstOrDefault() : null;
                var body = response.Content.Headers.ContentType?.MediaType == "text/event-stream"
                    ? await FirstEventAsync(await response.Content.ReadAsStreamAsync())
                    : await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    if (isRequest)
                    {
                        await WriteAsync(output, Failure(frame, $"The host at {options.Url} answered {(int)response.StatusCode}: {body}"));
                    }

                    continue;
                }

                if (string.IsNullOrWhiteSpace(body))
                {
                    continue;
                }

                if (JsonNode.Parse(body) is JsonObject answer && answer["result"]?["protocolVersion"] is { } version)
                {
                    protocol = version.GetValue<string>();
                }

                await WriteAsync(output, body);
            }
        }

        return 0;
    }

    private static async Task<string?> FirstEventAsync(Stream stream)
    {
        using var reader = new StreamReader(stream);
        var data = new List<string>();
        while (await reader.ReadLineAsync() is { } line)
        {
            if (line.Length == 0)
            {
                if (data.Count > 0)
                {
                    return string.Join("\n", data);
                }

                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                data.Add(line["data:".Length..].TrimStart());
            }
        }

        return data.Count > 0 ? string.Join("\n", data) : null;
    }

    private static string Failure(JsonObject frame, string message) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = frame["id"]?.DeepClone(),
            ["error"] = new JsonObject { ["code"] = HostUnreachable, ["message"] = message },
        }.ToJsonString();

    private static async Task WriteAsync(TextWriter output, string message)
    {
        await output.WriteLineAsync(message.Trim());
        await output.FlushAsync();
    }
}
