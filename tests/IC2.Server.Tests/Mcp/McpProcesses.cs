using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Xunit;

namespace IC2.Server.Tests.Mcp;

internal static class McpProcesses
{
    public static string Server()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            foreach (var configuration in new[] { "Debug", "Release" })
            {
                var candidate = Path.Combine(directory.FullName, "src", "IC2.Server", "bin", configuration, "net10.0", "IC2.Server.dll");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        throw new FileNotFoundException("IC2.Server.dll");
    }

    public static string Script(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "fixtures", "mcp", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(name);
    }

    public static ProcessStartInfo Start(params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add(Server());
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    public static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static async Task<bool> ListeningAsync(HttpClient http, CancellationToken cancellationToken)
    {
        try
        {
            using var probe = new HttpRequestMessage(HttpMethod.Get, "api/admin/campaigns");
            using var ignored = await http.SendAsync(probe, cancellationToken);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }
}

internal sealed class McpBot : IDisposable
{
    private readonly Channel<string> lines = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

    private readonly Process process;

    private readonly DirectoryInfo? directory;

    public DirectoryInfo? Folder => directory;

    private McpBot(Process process, DirectoryInfo? directory)
    {
        this.process = process;
        this.directory = directory;
        Stderr = process.StandardError.ReadToEndAsync();
        Completion = RunAsync();
    }

    public Task<int> Completion { get; }

    public Task<string> Stderr { get; }

    public IAsyncEnumerable<string> Lines => lines.Reader.ReadAllAsync();

    public static McpBot Start(string url, string token, string script)
    {
        var directory = Directory.CreateTempSubdirectory("ic2-bot-");
        var info = StartInfo(url, token, script);
        info.WorkingDirectory = directory.FullName;
        return new McpBot(Process.Start(info)!, directory);
    }

    public static ProcessStartInfo StartInfo(string url, string token, string script) =>
        McpProcesses.Start("bot", "--url", url, "--token", token, "--script", script, "--wait", "240");

    public static McpBot From(ProcessStartInfo info, DirectoryInfo? directory = null) =>
        new(Process.Start(info)!, directory);

    public async Task<List<string>> AllLinesAsync()
    {
        var all = new List<string>();
        await foreach (var line in Lines)
        {
            all.Add(line);
        }

        return all;
    }

    public void Dispose()
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit(10000);
        process.Dispose();
        directory?.Delete(recursive: true);
    }

    private async Task<int> RunAsync()
    {
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            await lines.Writer.WriteAsync(line);
        }

        lines.Writer.TryComplete();
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}

internal sealed class McpHost : IDisposable
{
    private McpHost(Process process, DirectoryInfo directory, string url, string admin)
    {
        this.process = process;
        this.directory = directory;
        Url = url;
        Admin = admin;
    }

    private readonly Process process;

    private readonly DirectoryInfo directory;

    public string Url { get; }

    public string Admin { get; }

    public string CampaignId { get; private set; } = string.Empty;

    public IReadOnlyDictionary<string, string> Seats { get; private set; } = new Dictionary<string, string>();

    public string DataDirectory => Path.Combine(directory.FullName, "host");

    public string Journal => Path.Combine(DataDirectory, "campaigns", CampaignId, "journal.jsonl");

    public string Seat(string nation) => Seats[nation];

    public McpBot StartBot(string nation, string script, string? url = null) =>
        McpBot.Start(url ?? Url + "/mcp", Seat(nation), script);

    public static async Task<McpHost> StartAsync()
    {
        var directory = Directory.CreateTempSubdirectory("ic2-host-");
        var url = $"http://127.0.0.1:{McpProcesses.FreePort()}";
        var process = Process.Start(McpProcesses.Start("serve", "--data-dir", Path.Combine(directory.FullName, "host"), "--urls", url))!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        string? admin = null;
        while (admin is null)
        {
            var line = await process.StandardOutput.ReadLineAsync(deadline.Token)
                ?? throw new InvalidOperationException("The host exited before it printed its tokens: " + await process.StandardError.ReadToEndAsync());
            if (line.StartsWith("  admin:", StringComparison.Ordinal))
            {
                admin = line["  admin:".Length..];
            }
        }

        using var http = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(60) };
        while (!await McpProcesses.ListeningAsync(http, deadline.Token))
        {
            await Task.Delay(200, deadline.Token);
        }

        return new McpHost(process, directory, url, admin);
    }

    public async Task CreateCampaignAsync(ulong? seed, int? llmTurnTimeoutSeconds, string southKind = "llm", string battles = "instant")
    {
        using var http = new HttpClient { BaseAddress = new Uri(Url), Timeout = TimeSpan.FromSeconds(60) };
        using var created = new HttpRequestMessage(HttpMethod.Post, "api/admin/campaigns")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new
                {
                    scenarioId = "example-tiny-duel",
                    seats = new Dictionary<string, string> { ["north-realm"] = "llm", ["south-realm"] = southKind },
                    battles,
                    llmTurnTimeoutSeconds,
                    seed,
                }),
                Encoding.UTF8,
                "application/json"),
        };
        created.Headers.Authorization = new("Bearer", Admin);
        using var response = await http.SendAsync(created);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        CampaignId = json["campaign"]!["campaignId"]!.GetValue<string>();
        Seats = json["seatTokens"]!.AsObject().ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>(), StringComparer.Ordinal);
    }

    public static string[] JournalWithoutTimes(string path) =>
        File.ReadAllLines(path).Select(line => JsonNode.Parse(line)!).Select(node =>
        {
            node.AsObject().Remove("timeUtc");
            return node.ToJsonString();
        }).ToArray();

    public void Dispose()
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit(10000);
        process.Dispose();
        directory.Delete(recursive: true);
    }
}
