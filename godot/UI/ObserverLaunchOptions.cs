namespace IC2.Slice.UI;

/// <summary>User arguments after Godot's -- separator. Ordinary startup remains menu-driven.</summary>
public sealed record ObserverLaunchOptions(bool Observe = false, bool Loop = false,
    string? ScenarioId = null, ulong? Seed = null, string? RecordingDirectory = null, bool CompleteCampaign = false,
    string? FollowNationId = null, string? StrategistNationId = null, string? DemoNation = null, bool VerifyDemo = false)
{
    public static ObserverLaunchOptions Parse(IEnumerable<string> arguments)
    {
        var observe = false;
        var verify = false;
        string? demo = null;
        var loop = false;
        var complete = false;
        string? scenario = null, recording = null, follow = null, strategist = null;
        ulong? seed = null;
        foreach (var argument in arguments)
        {
            if (argument == "--observe") observe = true;
            else if (argument == "--observe-verify") verify = true;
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
        return new(observe, loop, scenario, seed, recording, complete, follow, strategist, demo, verify);
    }
}
