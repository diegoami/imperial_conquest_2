using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IC2.Experiments;

/// <summary>Who plays the designated seat. <c>Name</c> "production" is the engine's own AI.</summary>
public sealed record PlayerInfo(string Name, string Version, string Settings);

public sealed record Setup(string ScenarioId, string Seat, ulong Seed, string Battles, string Controller, int RoundCap);

/// <param name="SourceHash">SHA-256 over the engine's sources: the same in every checkout of the same code.</param>
/// <param name="Fingerprint">SHA-256 of the built assembly, which the host compares; it differs between checkouts.</param>
public sealed record EngineInfo(string Commit, bool Modified, string SourceHash, string Fingerprint);

public sealed record Peak(int Cities, int Round);

public sealed record Battles(int FieldWon, int FieldLost, int SiegesWon, int SiegesFailed, int CitiesDefended, int CitiesLostToSiege);

/// <param name="Outcome">won, other-won, expired, seat-lost, stalled or incomplete: the designated seat's result.</param>
/// <param name="GameEnding">How the game itself stood when the run stopped: won, expired, or undecided.</param>
public sealed record Result(
    string Outcome,
    string Termination,
    string GameEnding,
    string? Winner,
    int Rounds,
    int NationTurns,
    int? SeatLostInRound,
    int TotalCities,
    int CitiesAtStart,
    int CitiesAtEnd,
    Peak Peak,
    int CitiesGained,
    int CitiesLost,
    int SurvivingOpponents,
    int OrdersAccepted,
    int OrdersRefused,
    SortedDictionary<string, int> RefusalsByCode,
    Battles Battles,
    int IdleRounds,
    string FinalStateHash);

/// <summary>Wall time, kept apart from the result because it is never the same twice.</summary>
public sealed record Timing(double Seconds, double MillisecondsPerRound, double SlowestRoundMilliseconds);

public sealed record Manifest(
    int FormatVersion,
    string RunId,
    string Status,
    DateTimeOffset StartedUtc,
    PlayerInfo Player,
    Setup Setup,
    string Opponents,
    string ControllerNote,
    EngineInfo Engine,
    SortedDictionary<string, string> Inputs,
    Result? Result,
    Timing? Timing,
    SortedDictionary<string, string>? Files)
{
    public const int Current = 1;
}

/// <summary>One line of rounds.jsonl. Nothing in it depends on the clock or the machine.</summary>
public sealed record RoundRow(
    int Round,
    int NationTurns,
    int YearBc,
    int Season,
    int Week,
    int Cities,
    int PeakCities,
    int Gained,
    int Lost,
    int Treasury,
    int Unity,
    int TaxRate,
    int Armies,
    int Troops,
    int FieldStrength,
    int Fleets,
    int TrainingTroops,
    int OrdersAccepted,
    int OrdersRefused,
    int SurvivingOpponents,
    SortedDictionary<string, int> CitiesByNation,
    string StateHash);

public static class Json
{
    private static readonly JsonSerializerOptions Line = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    private static readonly JsonSerializerOptions Page = new(Line) { WriteIndented = true };

    public static string Compact<T>(T value) => JsonSerializer.Serialize(value, Line);

    public static string Indented<T>(T value) => JsonSerializer.Serialize(value, Page) + "\n";

    public static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, Line) ?? throw new InvalidDataException("empty JSON");
}

/// <summary>What the run was made from, so another session can tell whether it has the same.</summary>
public static class Identity
{
    public static string Root { get; } = FindRoot();

    public static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    public static EngineInfo Engine()
    {
        var folder = Path.Combine(Root, "src", "IC2.Engine");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var path in Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith("obj/", StringComparison.Ordinal) && !path.StartsWith("bin/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(path + "\n" + File.ReadAllText(Path.Combine(folder, path)).ReplaceLineEndings("\n") + "\n"));
        }

        return new EngineInfo(
            Git("rev-parse HEAD") ?? "unknown",
            Git("status --porcelain -- src data") is not "",
            Convert.ToHexStringLower(hash.GetHashAndReset()),
            IC2.Host.Persistence.EngineFingerprint.Current);
    }

    public static SortedDictionary<string, string> Inputs(string scenarioId, string worldId, string rulesetId)
    {
        var data = Path.Combine(Root, "data");
        var world = Path.Combine(data, "worlds", worldId + ".json");
        var text = File.ReadAllText(world);
        var files = new List<string> { world, Path.Combine(data, "rulesets", rulesetId + ".json"), Path.Combine(data, "scenarios", scenarioId + ".json") };
        files.AddRange(Directory.GetFiles(Path.Combine(data, "worlds"), "*.b64").Where(path => text.Contains("\"" + Path.GetFileName(path), StringComparison.Ordinal) || text.Contains("/" + Path.GetFileName(path), StringComparison.Ordinal)));
        return new SortedDictionary<string, string>(
            files.ToDictionary(path => Path.GetRelativePath(Root, path).Replace('\\', '/'), Sha), StringComparer.Ordinal);
    }

    private static string? Git(string arguments)
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var text = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            return git.ExitCode == 0 ? text : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "IC2.sln")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("IC2.sln was not found above the tool; run it from a checkout.");
    }
}
