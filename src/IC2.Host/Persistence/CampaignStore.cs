using System.Text.Json;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host.Campaigns;
using IC2.Host.Observation;

namespace IC2.Host.Persistence;

public sealed record JournalEntry(
    int Seq,
    DateTimeOffset TimeUtc,
    string Kind,
    string Actor,
    string? RequestId,
    string? Verb,
    string? Line,
    bool? Accepted,
    string? Code,
    string? Message,
    int TurnIndex,
    string StateHash,
    IReadOnlyList<string>? Lines,
    string? File)
{
    [JsonIgnore]
    public bool HasLine => Line is not null;

    [JsonIgnore]
    public bool Executed => Kind is "order" or "auto_pass";
}

public sealed record CampaignRecord(
    int FormatVersion,
    string CampaignId,
    DateTimeOffset CreatedUtc,
    string? OptionsScenarioId,
    string ResolvedScenarioId,
    string? OpeningSavePath,
    ulong? Seed,
    IReadOnlyDictionary<string, SeatKind> Seats,
    HumanBattleMode Battles,
    string EngineHash,
    IReadOnlyDictionary<string, string> TokenHashes);

public sealed record JournalRead(IReadOnlyList<JournalEntry> Entries, int? TruncatedAfterSeq, int LinesToKeep);

public sealed record Checkpoint(int Seq, string Path);

public sealed class RecoveryException(string campaignId, string message) : Exception(message)
{
    public string CampaignId { get; } = campaignId;
}

public sealed record RecoveryIssue(string CampaignId, string Message);

public static class TokenHash
{
    public static string Of(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public static class EngineFingerprint
{
    private static readonly Lazy<string> Value = new(Compute);

    public static string Current => Value.Value;

    private static string Compute()
    {
        var location = typeof(GameSession).Assembly.Location;
        var bytes = location.Length > 0 && File.Exists(location)
            ? SHA256.HashData(File.ReadAllBytes(location))
            : SHA256.HashData(typeof(GameSession).Assembly.ManifestModule.ModuleVersionId.ToByteArray());
        return Convert.ToHexStringLower(bytes);
    }
}

public static class AtomicFile
{
    public static void WriteAllText(string path, string text)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text, new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }

    public static void AppendLine(string path, string line)
    {
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(flushToDisk: true);
    }
}

public sealed class CampaignStore
{
    public const int FormatVersion = 1;
    private const string JournalFileName = "journal.jsonl";
    private const string RecordFileName = "campaign.json";
    private const string CheckpointDirectoryName = "checkpoints";

    private CampaignStore(string campaignId, string directory)
    {
        CampaignId = campaignId;
        Directory = directory;
    }

    public string CampaignId { get; }

    public string Directory { get; }

    public string JournalPath => Path.Combine(Directory, JournalFileName);

    public string RecordPath => Path.Combine(Directory, RecordFileName);

    public string CheckpointDirectory => Path.Combine(Directory, CheckpointDirectoryName);

    public static string CampaignDirectory(string dataDirectory, string campaignId) =>
        Path.Combine(dataDirectory, "campaigns", campaignId);

    public static CampaignStore Create(string dataDirectory, string campaignId)
    {
        var directory = CampaignDirectory(dataDirectory, campaignId);
        System.IO.Directory.CreateDirectory(Path.Combine(directory, CheckpointDirectoryName));
        return new CampaignStore(campaignId, directory);
    }

    public static IEnumerable<CampaignStore> OpenAll(string dataDirectory)
    {
        var root = Path.Combine(dataDirectory, "campaigns");
        if (!System.IO.Directory.Exists(root))
        {
            yield break;
        }

        foreach (var directory in System.IO.Directory.GetDirectories(root).OrderBy(path => path, StringComparer.Ordinal))
        {
            yield return new CampaignStore(Path.GetFileName(directory), directory);
        }
    }

    public CampaignRecord ReadRecord() => HostJson.Deserialize<CampaignRecord>(File.ReadAllText(RecordPath))
        ?? throw new RecoveryException(CampaignId, "campaign.json is empty");

    public void WriteRecord(CampaignRecord record) => AtomicFile.WriteAllText(RecordPath, HostJson.Serialize(record));

    public void AppendJournal(JournalEntry entry) => AtomicFile.AppendLine(JournalPath, HostJson.Serialize(entry));

    public JournalRead ReadJournal()
    {
        var lines = File.Exists(JournalPath) ? File.ReadAllLines(JournalPath) : Array.Empty<string>();
        var entries = new List<JournalEntry>();
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].Length == 0)
            {
                continue;
            }

            JournalEntry? entry;
            try
            {
                entry = HostJson.Deserialize<JournalEntry>(lines[index]);
            }
            catch (JsonException)
            {
                entry = null;
            }

            if (entry is not null)
            {
                entries.Add(entry);
                continue;
            }

            if (index == lines.Length - 1)
            {
                return new JournalRead(entries, entries.Count == 0 ? 0 : entries[^1].Seq, index);
            }

            throw new RecoveryException(CampaignId, $"journal line {index + 1} is unreadable; the campaign was not opened.");
        }

        return new JournalRead(entries, null, lines.Length);
    }

    public void TrimJournal(int linesToKeep)
    {
        var kept = File.Exists(JournalPath) ? File.ReadAllLines(JournalPath).Take(linesToKeep).ToArray() : Array.Empty<string>();
        AtomicFile.WriteAllText(JournalPath, kept.Length == 0 ? string.Empty : string.Join("\n", kept) + "\n");
    }

    public string CheckpointName(int seq) => $"{seq:D8}.json";

    public void WriteCheckpoint(int seq, SaveGame save)
    {
        System.IO.Directory.CreateDirectory(CheckpointDirectory);
        AtomicFile.WriteAllText(
            Path.Combine(CheckpointDirectory, CheckpointName(seq)),
            SaveManager.Serialize(save));
    }

    public Checkpoint? LatestCheckpoint()
    {
        if (!System.IO.Directory.Exists(CheckpointDirectory))
        {
            return null;
        }

        var files = System.IO.Directory.GetFiles(CheckpointDirectory, "*.json");
        return files.Length == 0
            ? null
            : files
                .Select(path => (Path: path, Seq: int.TryParse(Path.GetFileNameWithoutExtension(path), NumberStyles.None, CultureInfo.InvariantCulture, out var seq) ? seq : -1))
                .Where(file => file.Seq >= 0)
                .OrderByDescending(file => file.Seq)
                .Select(file => new Checkpoint(file.Seq, file.Path))
                .FirstOrDefault();
    }

    public void DeleteCheckpointsExcept(int seq)
    {
        if (!System.IO.Directory.Exists(CheckpointDirectory))
        {
            return;
        }

        foreach (var path in System.IO.Directory.GetFiles(CheckpointDirectory, "*.json"))
        {
            if (Path.GetFileName(path) != CheckpointName(seq))
            {
                File.Delete(path);
            }
        }
    }

    public void DeleteCheckpoints()
    {
        if (System.IO.Directory.Exists(CheckpointDirectory))
        {
            System.IO.Directory.Delete(CheckpointDirectory, recursive: true);
        }
    }

    public static string Export(string targetDirectory, CampaignRecord record, IEnumerable<string> lines)
    {
        System.IO.Directory.CreateDirectory(targetDirectory);
        AtomicFile.WriteAllText(Path.Combine(targetDirectory, RecordFileName), HostJson.Serialize(record));
        var replay = Path.Combine(targetDirectory, "replay.txt");
        AtomicFile.WriteAllText(replay, string.Join('\n', lines) + (lines.Any() ? "\n" : string.Empty));
        return replay;
    }
}
