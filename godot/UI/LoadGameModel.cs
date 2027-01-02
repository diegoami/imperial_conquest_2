using IC2.Engine.Import;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;

namespace IC2.Slice.UI;

/// <summary>
/// T165 (#1021, from bug #1002): opens a chosen file path from the Load game screen. No Godot types, so
/// <c>tests/IC2.Engine.Tests/Ui/LoadGameModelTests.cs</c> links this file and exercises it in plain xunit.
/// A <c>.json</c> goes through <see cref="SaveManager.LoadFile"/> exactly as a listed save always did; a
/// <c>.sav</c> goes through <see cref="OriginalSaveImporter.Import"/> onto the shipped
/// <see cref="OriginalSaveImporter.RequiredWorldId"/> world and ruleset, with the shipped scenario of the
/// same id supplying the seed. Either returns a session or a message naming the file; nothing throws.
/// </summary>
/// <remarks>
/// <strong>[designed]</strong> a <c>.sav</c> with no human seat is refused with a message. Searched: the
/// importer seats each nation from the save's own human flag (<c>OriginalSaveImporter.cs</c>), and the
/// 54-save fixtures corpus; the original game always has at least one human nation, so a save without one
/// is corrupt or not a game in progress, and a session with no human seat has nobody to play.
/// </remarks>
public static class LoadGameModel
{
    /// <summary>The file extensions Browse offers, lower case.</summary>
    public static readonly IReadOnlyList<string> OpenableExtensions = new[] { ".json", ".sav" };

    /// <summary>What opening a path produced: a session (with the path it came from), or a message.</summary>
    public sealed record Outcome(GameSession? Session, string? Message, string Path)
    {
        public bool Succeeded => Session is not null;
    }

    /// <summary>True when <paramref name="path"/> ends in an extension Browse offers (case-insensitive).</summary>
    public static bool IsOpenable(string path) =>
        OpenableExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>The files of <paramref name="folder"/> (top level only) that Browse offers, sorted by name.</summary>
    public static IReadOnlyList<string> ListOpenable(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return Array.Empty<string>();
        }

        return Directory.GetFiles(folder, "*", SearchOption.TopDirectoryOnly)
            .Where(IsOpenable)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>A native save row, retaining its actual path for Continue.</summary>
    public sealed record NativeSaveRow(string Path, string Text, DateTime LastWriteTimeUtc);

    /// <summary>Rows from the game saves folder and the last browsed folder, without recursive scans.</summary>
    public static IReadOnlyList<NativeSaveRow> ListNativeSaves(string folder, string? recentFolder = null)
    {
        var rows = new List<NativeSaveRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddFolder(folder, external: false);
        if (!string.IsNullOrWhiteSpace(recentFolder)) AddFolder(recentFolder, external: true);
        return rows
            .OrderByDescending(row => row.LastWriteTimeUtc)
            .ThenBy(row => System.IO.Path.GetFileName(row.Path), StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => System.IO.Path.GetFileName(row.Path), StringComparer.Ordinal)
            .ToList();

        void AddFolder(string path, bool external)
        {
            if (!Directory.Exists(path)) return;
            try
            {
                foreach (var file in Directory.GetFiles(path, "*", SearchOption.TopDirectoryOnly).Where(IsOpenable))
                    if (seen.Add(Path.GetFullPath(file))) rows.Add(NativeRow(file, external));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }
    }

    /// <summary>A missing or stale recent-folder preference does not affect the normal save list.</summary>
    public static string? ReadRecentFolder(string preferencePath)
    {
        try
        {
            var folder = File.ReadAllText(preferencePath).Trim();
            return Directory.Exists(folder) ? folder : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Remember only a folder path; a failed preference write never blocks opening a save.</summary>
    public static void RememberRecentFolder(string preferencePath, string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preferencePath)!);
            File.WriteAllText(preferencePath, Path.GetFullPath(folder));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
    }

    private static NativeSaveRow NativeRow(string path, bool external)
    {
        string text;
        var modified = DateTime.MinValue;
        try
        {
            modified = File.GetLastWriteTimeUtc(path);
            if (string.Equals(Path.GetExtension(path), ".sav", StringComparison.OrdinalIgnoreCase))
            {
                text = $"{Path.GetFileName(path)} — original save";
            }
            else
            {
                var summary = SaveManager.PeekSummaryFile(path);
                text = $"{Path.GetFileName(path)} — {summary.ScenarioId}, turn {summary.TurnIndex}";
            }
        }
        catch (Exception ex)
        {
            text = $"{Path.GetFileName(path)} — could not be read ({ex.Message})";
        }
        if (external) text += $" · {Path.GetFileName(Path.GetDirectoryName(path))}";
        return new NativeSaveRow(path, text, modified);
    }

    /// <summary>Opens <paramref name="path"/>; every failure becomes a message naming the file.</summary>
    public static Outcome Open(string path, GameDataRepository repository, HumanBattleMode humanBattles = HumanBattleMode.Instant,
        Func<ResolvedSave, GameSession>? resumeStrategist = null)
    {
        var name = Path.GetFileName(path);
        try
        {
            if (!File.Exists(path))
            {
                return Fail(path, $"Could not open '{name}': the file does not exist.");
            }

            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".json" => OpenJson(path, repository, humanBattles, resumeStrategist),
                ".sav" => OpenOriginal(path, repository, humanBattles),
                _ => Fail(path, $"Could not open '{name}': only .json and .sav files can be loaded."),
            };
        }
        catch (Exception ex)
        {
            return Fail(path, $"Could not open '{name}': {ex.Message}");
        }
    }

    private static Outcome OpenJson(string path, GameDataRepository repository, HumanBattleMode humanBattles,
        Func<ResolvedSave, GameSession>? resumeStrategist)
    {
        var name = Path.GetFileName(path);
        ResolvedSave resolved;
        try
        {
            // T294e/#1846: repository-first resolution, falling back to the save's own embedded
            // world/scenario — a generated save reloads without its generator or the shipped data set.
            resolved = SaveManager.LoadFile(path, repository);
        }
        catch (UnresolvedReferenceException ex)
        {
            return Fail(
                path,
                $"'{name}' was saved by a different version of the game: it needs content this version does not have "
                + $"({ex.Kind} '{ex.Id}'). Open it in the newer version, or update this one.");
        }
        catch (Exception ex)
        {
            return Fail(path, $"Could not load '{name}': {ex.Message}");
        }

        if (resolved.Save.StrategistObserver is not null && resumeStrategist is not null)
            return new Outcome(resumeStrategist(resolved), null, path);

        return new Outcome(
            new GameSession(resolved.World, resolved.Ruleset, resolved.Scenario, resolved.Save)
            {
                HumanBattles = humanBattles,
            },
            null,
            path);
    }

    private static Outcome OpenOriginal(string path, GameDataRepository repository, HumanBattleMode humanBattles)
    {
        var name = Path.GetFileName(path);
        var world = repository.WorldById(OriginalSaveImporter.RequiredWorldId);
        var ruleset = repository.RulesetById(OriginalSaveImporter.RequiredRulesetId);
        var scenario = repository.ScenarioById(OriginalSaveImporter.RequiredWorldId);
        if (world is null || ruleset is null || scenario is null)
        {
            return Fail(path, $"Could not import '{name}': this build lacks the classical-mediterranean world, scenario or the classical-faithful ruleset.");
        }

        SaveGame save;
        try
        {
            var bytes = File.ReadAllBytes(path);
            var stem = Path.GetFileNameWithoutExtension(path);
            save = OriginalSaveImporter.Import(
                bytes, name, world, ruleset, scenario, saveId: "imported-" + stem, saveLabel: "Imported " + stem).Save;
        }
        catch (SaveContextMismatchException ex)
        {
            return Fail(path, $"Could not import '{name}': {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            return Fail(path, $"Could not import '{name}': {ex.Message}");
        }

        if (!save.State.Nations.Any(n => n.Control == SeatControl.Human))
        {
            return Fail(path, $"Could not import '{name}': the save has no human nation to play.");
        }

        return new Outcome(new GameSession(world, ruleset, scenario, save) { HumanBattles = humanBattles }, null, path);
    }

    private static Outcome Fail(string path, string message) => new(null, message, path);
}
