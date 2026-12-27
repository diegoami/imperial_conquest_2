using System.Text.Json;
using IC2.Engine.Core;
using IC2.Engine.Presentation;

namespace IC2.Slice.UI;

/// <summary>The desktop and browser build from the same player-report showcase catalog.</summary>
public sealed record ObserverDemo(string Nation, ulong Seed, int Round, string FinalStateHash)
{
    public static ObserverDemo[] Catalog()
    {
        using var stream = typeof(ObserverDemo).Assembly.GetManifestResourceStream("IC2.StrategistDemos.json")!;
        return JsonSerializer.Deserialize<ObserverDemo[]>(stream, JsonSerializerOptions.Web)!;
    }

    public static ObserverDemo Load(string nation)
    {
        var demos = Catalog();
        return demos.SingleOrDefault(d => d.Nation == nation)
            ?? throw new ArgumentException($"Unknown showcase '{nation}'. Choose {string.Join(", ", demos.Select(d => d.Nation))}.");
    }

    public void Configure(GameSession session)
    {
        session.ObserverTacticalBattles = true;
        session.StrategistImprovedGeneral = true;
        session.ComputerBattles = ComputerBattleMode.Map;
        session.LegacyMapPeace = true;
        session.RepeatInterruptedTurn = false;
        session.StrategicUndoEnabled = false;
    }

    public bool Matches(GameSession session, out string summary)
    {
        var hash = GameStateHash.Compute(session.State);
        var cities = session.State.Cities.Count(c => c.Owner == Nation);
        var round = session.State.Calendar.TurnIndex;
        summary = $"{Nation} seed={Seed} round={round} cities={cities} hash={hash}";
        return session.IsGameOver && round == Round && hash == FinalStateHash;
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
