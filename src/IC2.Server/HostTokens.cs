using System.Security.Cryptography;
using System.Text;
using IC2.Host.Observation;
using IC2.Host.Persistence;

namespace IC2.Server;

public sealed record ServerOptions
{
    public string DataDirectory { get; init; } = string.Empty;

    public string GameDataDirectory { get; init; } = string.Empty;

    public string? AllowOrigin { get; init; }

    public int RequestsPerMinute { get; init; } = 120;

    public int Burst { get; init; } = 30;

    public int MaximumBodyBytes { get; init; } = 16 * 1024;

    public bool EnableFaultEndpoint { get; init; }

    public bool StartClock { get; init; } = true;

    public string? Urls { get; init; }

    public string HostFilePath => Path.Combine(DataDirectory, "host.json");
}

public sealed record HostTokens(IReadOnlyDictionary<string, string> Hashes, IReadOnlyList<string> NewlyIssued);

public static class HostTokenStore
{
    private const string AdminKey = "admin";
    private const string SpectatorKey = "spectator";

    public static HostTokens Open(ServerOptions options)
    {
        Directory.CreateDirectory(options.DataDirectory);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var issued = new List<string>();
        if (File.Exists(options.HostFilePath))
        {
            var stored = HostJson.Deserialize<Dictionary<string, string>>(File.ReadAllText(options.HostFilePath))
                ?? throw new InvalidOperationException("host.json is empty.");
            foreach (var (key, hash) in stored)
            {
                hashes[key] = hash;
            }
        }

        var changed = false;
        foreach (var key in new[] { AdminKey, SpectatorKey })
        {
            if (!hashes.ContainsKey(key))
            {
                var token = NewToken();
                issued.Add(key + ":" + token);
                hashes[key] = TokenHash.Of(token);
                changed = true;
            }
        }

        if (changed || !File.Exists(options.HostFilePath))
        {
            AtomicFile.WriteAllText(options.HostFilePath, HostJson.Serialize(hashes));
        }

        return new HostTokens(hashes, issued);
    }

    public static string? RoleOf(HostTokens tokens, string presented)
    {
        if (string.IsNullOrWhiteSpace(presented))
        {
            return null;
        }

        var hash = TokenHash.Of(presented);
        return tokens.Hashes.FirstOrDefault(pair => pair.Value == hash).Key;
    }

    private static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
