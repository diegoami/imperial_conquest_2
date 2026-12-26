using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Victory;

namespace IC2.Experiments;

/// <summary>Validate a saved observer journal without invoking the campaign planner.</summary>
internal static class ObserverOrderReplay
{
    private sealed record Header(string Scenario, string Nation, ulong Seed, string Battles,
        string? BattleInformation, string? ComputerBattles, string? MapPeace, bool RepeatTurn);
    private sealed record Step(int Round, string Seat, string[] Commands, string Hash);
    private sealed record Ending(int Round, int Cities, string? Winner, string VictoryStatus, string FinalStateHash);

    public static int Run(Options options)
    {
        using var file = File.OpenText(options.Need("orders"));
        T Next<T>() => Json.Read<T>(file.ReadLine() ?? throw new DivergedException("truncated journal"));
        var h = Next<Header>();
        if (h.Battles is not ("focus-v3" or "focus-v2" or "computer-generals" or "instant")
            || h.ComputerBattles is not (null or "map" or "formula")
            || h.MapPeace is not (null or "legacy" or "auto")
            || h.BattleInformation is not (null or "full" or "player"))
            throw new DivergedException("unknown observer rules");
        var game = Runner.Resolve(h.Scenario);
        var scenario = game.Scenario with
        {
            Seats = ValueList.From(game.Scenario.Seats.Select(s => s with { Control = SeatControl.Ai })),
        };
        // Pre-option journals used exact Focus, tactical computer battles without peace
        // (instant for quick campaigns), and no repeat.
        var player = h.BattleInformation == "player";
        var session = new GameSession(game.World, game.Ruleset, scenario, seedOverride: h.Seed)
        {
            ObserverTacticalBattles = h.Battles != "instant",
            StrategistImprovedGeneral = h.Battles is "focus-v2" or "focus-v3",
            StrategistTacticalPolicy = h.Battles == "focus-v3" ? new FocusV3(player) : new ImprovedComputerGeneral(player),
            ComputerBattles = h.ComputerBattles == "formula" || h.ComputerBattles == null && h.Battles == "instant"
                ? ComputerBattleMode.Formula : ComputerBattleMode.Map,
            LegacyMapPeace = h.MapPeace is null or "legacy",
            RepeatInterruptedTurn = h.RepeatTurn,
        };
        string[] commands = [];
        session.SetObserverStrategist(h.Nation, submit =>
        {
            foreach (var command in commands) submit(command);
        });
        var steps = 0;
        while (!session.IsGameOver)
        {
            var step = Next<Step>();
            if (session.State.ActiveNationId != step.Seat || session.State.Calendar.TurnIndex != step.Round
                || step.Commands == null || step.Commands.Length != 0 && step.Seat != h.Nation)
                throw new DivergedException($"seat at step {steps}");
            commands = step.Commands;
            session.Submit("observer-step");
            if (GameStateHash.Compute(session.State) != step.Hash)
                throw new DivergedException($"state at step {steps}");
            steps++;
        }
        var end = Next<Ending>();
        var verdict = VictoryEvaluator.Evaluate(session.State, session.Ruleset, scenario);
        if (file.ReadLine() != null || end.Round != session.State.Calendar.TurnIndex
            || end.Cities != session.State.CountCitiesOwnedBy(h.Nation)
            || end.Winner != verdict.WinningNationId || end.VictoryStatus != verdict.Status.ToString()
            || end.FinalStateHash != GameStateHash.Compute(session.State))
            throw new DivergedException("terminal result");
        Console.WriteLine(Json.Compact(new { h.Nation, h.Seed, steps, end.FinalStateHash }));
        return 0;
    }
}
