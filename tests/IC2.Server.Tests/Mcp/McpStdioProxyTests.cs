using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Server.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace IC2.Server.Tests.Mcp;

public sealed class McpStdioProxyTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task The_proxy_serves_the_host_s_tools_and_calls_get_status()
    {
        using var host = await StartHostAsync();
        await using var http = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(host.Url + "/mcp"),
                AdditionalHeaders = new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = "Bearer " + host.Seat("north-realm") },
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            new HttpClient(),
            loggerFactory: null,
            ownsHttpClient: true);
        await using var direct = await McpClient.CreateAsync(http, new McpClientOptions(), null, None);
        var stdio = StdioTransport(host.Url + "/mcp", null, host.Seat("north-realm"));
        await using var proxied = await McpClient.CreateAsync(stdio, new McpClientOptions(), null, None);

        var expected = (await direct.ListToolsAsync(new ListToolsRequestParams(), None)).Tools;
        var actual = (await proxied.ListToolsAsync(new ListToolsRequestParams(), None)).Tools;
        Assert.Equal(expected.Select(tool => JsonSerializer.Serialize(tool)), actual.Select(tool => JsonSerializer.Serialize(tool)));

        var status = (await proxied.CallToolAsync("get_status", null, null, null, None)).StructuredContent!.Value;
        Assert.Equal("north-realm", status.GetProperty("you").GetProperty("nationId").GetString());
        Assert.Equal(McpApi.ServerName, proxied.ServerInfo!.Name);
    }

    [Fact]
    public async Task Stdout_carries_nothing_but_json_rpc()
    {
        using var host = await StartHostAsync();
        var directory = Directory.CreateTempSubdirectory("ic2-t317-");
        try
        {
            var info = McpProcesses.Start("mcp", "--url", host.Url + "/mcp", "--token", host.Seat("north-realm"));
            info.WorkingDirectory = directory.FullName;
            using var process = Process.Start(info)!;
            var stdout = process.StandardOutput.ReadToEndAsync(None);
            var stderr = process.StandardError.ReadToEndAsync(None);
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"capture","version":"1"}}}""");
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            await process.StandardInput.WriteLineAsync("this is not a JSON-RPC message");
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_status","arguments":{}}}""");
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"get_map","arguments":{"x":"abc"}}}""");
            process.StandardInput.Close();
            await process.WaitForExitAsync(None);

            Assert.Equal(0, process.ExitCode);
            var frames = (await stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal([1L, 2L, 3L, 4L], frames.Select(frame => JsonNode.Parse(frame)!["id"]!.GetValue<long>()).ToArray());
            Assert.All(frames, frame => Assert.Equal("2.0", JsonNode.Parse(frame)!["jsonrpc"]!.GetValue<string>()));
            Assert.Equal(26, JsonNode.Parse(frames[1])!["result"]!["tools"]!.AsArray().Count);
            Assert.Equal("north-realm", JsonNode.Parse(frames[2])!["result"]!["structuredContent"]!["you"]!["nationId"]!.GetValue<string>());
            Assert.True(JsonNode.Parse(frames[3])!["result"]!["isError"]!.GetValue<bool>());
            Assert.Contains("not a JSON-RPC message", await stderr, StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFileSystemEntries(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData()]
    [InlineData("mcp")]
    [InlineData("mcp", "--url", "not an address")]
    [InlineData("mcp", "--url", "http://127.0.0.1:5173/mcp")]
    [InlineData("mcp", "--nonsense")]
    [InlineData("bot")]
    [InlineData("bot", "--url", "http://127.0.0.1:5173/mcp", "--script", "no-such-script.jsonl")]
    public async Task Argument_errors_go_to_stderr_with_a_non_zero_exit(params string[] arguments)
    {
        using var process = Process.Start(McpProcesses.Start(arguments))!;
        var stdout = process.StandardOutput.ReadToEndAsync(None);
        var stderr = process.StandardError.ReadToEndAsync(None);
        await process.WaitForExitAsync(None);

        Assert.Equal(2, process.ExitCode);
        Assert.Equal(string.Empty, await stdout);
        Assert.False(string.IsNullOrWhiteSpace(await stderr));
    }

    [Fact]
    public async Task With_the_host_stopped_a_call_names_the_connection_and_creates_no_file()
    {
        var url = $"http://127.0.0.1:{McpProcesses.FreePort()}/mcp";
        var directory = Directory.CreateTempSubdirectory("ic2-t317-");
        try
        {
            var stdio = StdioTransport(url, directory.FullName, "seat-token-0123456789abcdef");
            var error = await Record.ExceptionAsync(() => McpClient.CreateAsync(stdio, new McpClientOptions(), null, None));

            Assert.NotNull(error);
            Assert.Contains(url, Flatten(error), StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFileSystemEntries(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task<McpHost> StartHostAsync()
    {
        var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(null, null);
        return host;
    }

    private static StdioClientTransport StdioTransport(string url, string? directory, string seat) =>
        new(
            new StdioClientTransportOptions
            {
                Name = "ic2",
                Command = "dotnet",
                Arguments = [McpProcesses.Server(), "mcp", "--url", url],
                EnvironmentVariables = new Dictionary<string, string?>(StringComparer.Ordinal) { [McpStdioProxy.TokenVariable] = seat },
                WorkingDirectory = directory,
                ShutdownTimeout = TimeSpan.FromSeconds(10),
            },
            loggerFactory: null);

    private static string Flatten(Exception error) =>
        error.Message + (error.InnerException is null ? "" : " " + Flatten(error.InnerException));
}
