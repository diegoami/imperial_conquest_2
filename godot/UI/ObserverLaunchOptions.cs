namespace IC2.Slice.UI;

[Flags]
public enum ObserverSidePanels { None = 0, Minimap = 1, Selection = 2, News = 4, Log = 8 }

[Flags]
public enum ObserverMinimapLayers { None = 0, Towns = 1, Armies = 2, Fleets = 4 }

/// <summary>User arguments after Godot's -- separator. Ordinary startup remains menu-driven.</summary>
public sealed record ObserverLaunchOptions(bool Observe = false, bool Loop = false,
    string? ScenarioId = null, ulong? Seed = null, string? RecordingDirectory = null, bool CompleteCampaign = false,
    string? FollowNationId = null, string? StrategistNationId = null, string? DemoNation = null, bool VerifyDemo = false,
    string? LoadCheckpoint = null, int? StopAfterRound = null, string? SaveCheckpoint = null,
    bool QuitAfterCheckpoint = false, bool AutoPlaySegment = false,
    ObserverSidePanels? SidePanels = null, ObserverMinimapLayers? MinimapLayers = null)
{
    public static ObserverLaunchOptions Parse(IEnumerable<string> arguments)
    {
        var observe = false;
        var verify = false;
        string? demo = null;
        var loop = false;
        var complete = false;
        var quit = false;
        var autoPlay = false;
        string? load = null, save = null;
        int? stop = null;
        ObserverSidePanels? panels = null;
        ObserverMinimapLayers? minimap = null;
        string? scenario = null, recording = null, follow = null, strategist = null;
        ulong? seed = null;
        foreach (var argument in arguments)
        {
            if (argument == "--observe") observe = true;
            else if (argument == "--observe-verify") verify = true;
            else if (argument == "--observe-quit") quit = true;
            else if (argument == "--observe-autoplay") autoPlay = true;
            else if (argument.StartsWith("--observe-panels=", StringComparison.Ordinal))
                panels = PresentationFlags<ObserverSidePanels>(argument, "--observe-panels=");
            else if (argument.StartsWith("--observe-minimap=", StringComparison.Ordinal))
                minimap = PresentationFlags<ObserverMinimapLayers>(argument, "--observe-minimap=");
            else if (argument.StartsWith("--observe-load=", StringComparison.Ordinal))
            {
                load = CheckpointPath(argument, "--observe-load=");
                observe = true;
            }
            else if (argument.StartsWith("--observe-save=", StringComparison.Ordinal))
                save = CheckpointPath(argument, "--observe-save=");
            else if (argument.StartsWith("--observe-until=", StringComparison.Ordinal))
            {
                if (!int.TryParse(argument["--observe-until=".Length..], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var round) || round < 1)
                    throw new ArgumentException("--observe-until needs a positive campaign round.");
                stop = round;
            }
            else if (argument.StartsWith("--observe-demo=", StringComparison.Ordinal))
            {
                if (demo is not null) throw new ArgumentException("Choose only one showcase.");
                demo = argument["--observe-demo=".Length..];
                if (string.IsNullOrWhiteSpace(demo)) throw new ArgumentException("--observe-demo needs a nation ID.");
                observe = true;
            }
            else if (argument == "--observe-loop") { observe = true; loop = true; }
            else if (argument == "--observe-complete") complete = true;
            else if (argument.StartsWith("--observe-scenario=", StringComparison.Ordinal))
            {
                scenario = argument["--observe-scenario=".Length..];
                if (string.IsNullOrWhiteSpace(scenario)) throw new ArgumentException("--observe-scenario needs a scenario ID.");
            }
            else if (argument.StartsWith("--observe-seed=", StringComparison.Ordinal))
            {
                if (!ulong.TryParse(argument["--observe-seed=".Length..], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                    throw new ArgumentException("--observe-seed needs an unsigned 64-bit integer.");
                seed = parsed;
            }
            else if (argument.StartsWith("--observe-recording=", StringComparison.Ordinal))
            {
                recording = argument["--observe-recording=".Length..];
                if (!Path.IsPathFullyQualified(recording)) throw new ArgumentException("--observe-recording needs an absolute output directory.");
            }
            else if (argument.StartsWith("--observe-follow=", StringComparison.Ordinal))
            {
                follow = argument["--observe-follow=".Length..];
                if (string.IsNullOrWhiteSpace(follow)) throw new ArgumentException("--observe-follow needs a nation ID.");
            }
            else if (argument.StartsWith("--observe-strategist=", StringComparison.Ordinal))
            {
                if (strategist is not null) throw new ArgumentException("Choose only one observer strategist.");
                strategist = argument["--observe-strategist=".Length..];
                if (string.IsNullOrWhiteSpace(strategist)) throw new ArgumentException("--observe-strategist needs a nation ID.");
            }
            else if (argument.StartsWith("--observe", StringComparison.Ordinal))
                throw new ArgumentException($"Unknown observer option '{argument}'. Use --observe or --observe-loop.");
        }
        if (verify && demo is null) throw new ArgumentException("--observe-verify requires --observe-demo.");
        if (demo is not null && (loop || scenario is not null || seed is not null || recording is not null || follow is not null || strategist is not null))
            throw new ArgumentException("A showcase specifies its own scenario, seed and Strategist and runs once.");
        if (!observe && (scenario is not null || seed is not null || recording is not null || follow is not null || strategist is not null))
            throw new ArgumentException("Observer scenario, seed, recording, follow and strategist options require --observe or --observe-loop.");
        if (recording is not null && !loop) throw new ArgumentException("Recording requires --observe-loop.");
        if (complete && recording is null) throw new ArgumentException("--observe-complete requires an observer recording directory.");
        if (load is not null && (demo is not null || loop || scenario is not null || seed is not null || follow is not null || strategist is not null || verify))
            throw new ArgumentException("A checkpoint already specifies the campaign and Strategist. Load it without fresh-start options.");
        if ((stop is not null && (!observe || loop || verify)) || (stop is null && (save is not null || autoPlay)) || (quit && save is null))
            throw new ArgumentException("Segment playback requires an observer and --observe-until. --observe-quit also needs --observe-save.");
        if (save is not null && load is null && demo is null && strategist is null)
            throw new ArgumentException("--observe-save requires a Strategist, showcase or checkpoint.");
        if (save is not null && load is not null && string.Equals(load, save, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Write the next checkpoint to a new file to keep the starting checkpoint.");
        if ((panels is not null || minimap is not null) && (!observe || verify))
            throw new ArgumentException("Observer panels and minimap layers require a playable observer session.");
        return new(observe, loop, scenario, seed, recording, complete, follow, strategist, demo, verify, load, stop, save, quit, autoPlay, panels, minimap);
    }

    private static T PresentationFlags<T>(string argument, string prefix) where T : struct, Enum
    {
        var choices = argument[prefix.Length..].Split(',', StringSplitOptions.TrimEntries);
        var names = Enum.GetNames<T>();
        if (choices.Any(choice => !names.Contains(choice, StringComparer.OrdinalIgnoreCase))
            || (choices.Length > 1 && choices.Contains("none", StringComparer.OrdinalIgnoreCase)))
            throw new ArgumentException($"{prefix[..^1]} accepts {string.Join(", ", names.Select(name => name.ToLowerInvariant()))}.");
        return Enum.Parse<T>(string.Join(',', choices), ignoreCase: true);
    }

    private static string CheckpointPath(string argument, string prefix)
    {
        var path = argument[prefix.Length..];
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"{prefix[..^1]} needs an absolute native .json path.");
        return Path.GetFullPath(path);
    }
}
