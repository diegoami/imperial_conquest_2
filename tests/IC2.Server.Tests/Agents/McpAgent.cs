using System.Diagnostics;
using System.Text.Json.Nodes;
using IC2.Server.Tests.Mcp;

namespace IC2.Server.Tests.Agents;

internal static class McpAgent
{
    public const string KeyVariable = "IC2_TEST_PROVIDER_KEY";

    public const string TokenVariable = "IC2_TEST_SEAT_TOKEN";

    public const string Model = "test-model";

    public static McpBot Start(McpHost host, string nation, FakeProvider provider, string key, DirectoryInfo directory, params string[] extra)
    {
        var info = StartInfo(host, nation, provider, directory, extra);
        info.Environment[KeyVariable] = key;
        return McpBot.From(info, directory);
    }

    public static ProcessStartInfo StartInfo(McpHost host, string nation, FakeProvider provider, DirectoryInfo directory, params string[] extra)
    {
        var config = Path.Combine(directory.FullName, "agents.json");
        File.WriteAllText(config, new JsonObject
        {
            ["providers"] = new JsonObject { [provider.Wire] = new JsonObject { ["baseUrl"] = provider.BaseUrl, ["apiKeyEnv"] = KeyVariable } },
            ["seats"] = new JsonObject { [host.CampaignId] = new JsonObject { [nation] = new JsonObject { ["tokenEnv"] = TokenVariable } } },
        }.ToJsonString());
        var info = McpProcesses.Start([
            "agent", "run",
            "--url", host.Url + "/mcp",
            "--campaign", host.CampaignId,
            "--seat", nation,
            "--provider", provider.Wire,
            "--model", Model,
            "--config", config,
            "--data-dir", Path.Combine(directory.FullName, "transcripts"),
            "--wait", "120",
            .. extra]);
        info.Environment[TokenVariable] = host.Seat(nation);
        return info;
    }

    public static string[] Transcripts(DirectoryInfo directory)
    {
        var root = Path.Combine(directory.FullName, "transcripts");
        return Directory.Exists(root)
            ? Directory.GetFiles(root, "*.json", SearchOption.AllDirectories).OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray()
            : [];
    }

    public static string NewKey() => "k" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(9)).ToLowerInvariant();
}
