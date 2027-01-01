using System.Text.Json;
using IC2.Engine.Core;
using IC2.Engine.Presentation;

namespace IC2.Slice.UI;

/// <summary>The desktop and browser build from the same player-report showcase catalog.</summary>
public sealed record ObserverDemo(IC2.Experiments.CampaignWatchEntry Entry)
{
    private sealed record Research(IC2.Experiments.CampaignWatchEntry[] Campaigns, IC2.Experiments.JointCampaignStart[] JointStarts);

    public string Nation => Entry.Nation;
    public ulong Seed => Entry.Seed;
    public int Round => Entry.Round;

    private static T Read<T>(string resource)
    {
        using var stream = typeof(ObserverDemo).Assembly.GetManifestResourceStream(resource)!;
        return JsonSerializer.Deserialize<T>(stream, JsonSerializerOptions.Web)!;
    }

    private static Research PublishedResearch() => Read<Research>("IC2.StrategistResearch.json");

    public static ObserverDemo[] Catalog() => IC2.Experiments.CampaignWatchEntry.WatchOrder(
        Read<IC2.Experiments.CampaignWatchEntry[]>("IC2.StrategistDemos.json").Concat(PublishedResearch().Campaigns))
        .Select(entry => new ObserverDemo(entry)).ToArray();

    public static IC2.Experiments.JointCampaignStart[] JointStarts() => PublishedResearch().JointStarts;

    public static ObserverDemo Load(string nation)
    {
        var demos = Catalog();
        return demos.SingleOrDefault(d => d.Entry.Id == nation)
            ?? throw new ArgumentException($"Unknown showcase '{nation}'. Choose {string.Join(", ", demos.Select(d => d.Entry.Id))}.");
    }

    public void Configure(GameSession session)
    {
        Entry.Start().Rules.Apply(session);
    }

    public bool Matches(GameSession session, out string summary)
    {
        var hash = GameStateHash.Compute(session.State);
        var cities = session.State.Cities.Count(c => c.Owner == Nation);
        var round = session.State.Calendar.TurnIndex;
        summary = $"{Nation} seed={Seed} round={round} cities={cities} hash={hash}";
        return Entry.Matches(session, hash);
    }

    public bool Verify(GameSession session)
    {
        var playback = new ObserverRunController();
        var battles = 0;
        var watched = 0;
        session.CaptureObserverBattle = (a, b) => a == Nation || b == Nation;
        playback.Play();
        while (playback.IsRunning && !session.IsGameOver && session.State.Calendar.TurnIndex <= Round)
        {
            if (playback.Advance(session) is not { } output) break;
            battles += output.ObserverBattles.Count;
            watched += output.ObserverBattles.Count(b => b.Frames.Count > 0);
        }
        var matched = Matches(session, out var summary);
        Godot.GD.Print($"Showcase verified={matched} {summary} fieldBattles={battles} watched={watched}");
        return matched;
    }
}
