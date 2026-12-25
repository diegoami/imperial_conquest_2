using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Victory;

namespace IC2.Experiments;

/// <summary>Runs the live observer turn path without desktop presentation delays.</summary>
internal static class ObserverStrategistRun
{
    internal static int Run(Options options)
    {
        var nation = options.Need("seat");
        var seed = ulong.Parse(options.Need("seed"), System.Globalization.CultureInfo.InvariantCulture);
        var battles = options.Get("battles") ?? "focus-v2";
        if (battles is not ("instant" or Runner.ComputerGenerals or "focus-v2" or "focus-v3"))
            throw new ArgumentException("--battles requires instant, computer-generals, focus-v2 or focus-v3.");
        var player = options.Get("player") ?? "strategist";
        if (player != "strategist" && !(player == "strategist-v4" && battles == "focus-v2"))
            throw new ArgumentException("observe-strategist accepts strategist, or strategist-v4 with Focus v2.");
        var resolved = Runner.Resolve(options.Get("scenario") ?? "classical-mediterranean");
        var scenario = resolved.Scenario with
        {
            Seats = ValueList.From(resolved.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        var session = new GameSession(resolved.World, resolved.Ruleset, scenario, seedOverride: seed)
        {
            ObserverTacticalBattles = battles != "instant",
            StrategistImprovedGeneral = battles is "focus-v2" or "focus-v3",
            StrategistTacticalPolicy = battles == "focus-v3" ? new FocusV3() : null,
        };
        var candidate = player == "strategist-v4";
        ObserverStrategist.Attach(session, nation, reinforcements: candidate);
        var path = options.Need("out");
        using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
        output.WriteLine(Json.Compact(new { scenario = scenario.Id, nation, seed, strategist = candidate ? "4" : ObserverStrategist.UsesV3(session) ? "3" : "2", battles, engine = Identity.Engine() }));
        var round = -1;
        var orders = 0;
        var fieldBattles = 0;
        while (true)
        {
            var state = session.State;
            var calendar = state.Calendar;
            var cities = state.CountCitiesOwnedBy(nation);
            if (round != calendar.TurnIndex)
            {
                round = calendar.TurnIndex;
                output.WriteLine(Json.Compact(new { round, cities }));
            }

            if (session.IsGameOver)
            {
                var verdict = VictoryEvaluator.Evaluate(state, session.Ruleset, session.Scenario);
                var report = Json.Compact(new
                {
                    round, yearBc = calendar.YearBc, cities, totalCities = state.Cities.Count,
                    ending = session.ObserverStrategistEnding, victoryStatus = verdict.Status.ToString(),
                    winner = verdict.WinningNationId, orders, fieldBattles, finalStateHash = GameStateHash.Compute(state),
                });
                output.WriteLine(report);
                Console.WriteLine(report);
                return 0;
            }

            var turn = session.Submit("observer-step");
            fieldBattles += turn.ObserverBattles.Count;
            orders += turn.Lines.Count(line => line.StartsWith("> ", StringComparison.Ordinal) && line != "> observer-step");
            if (state.Calendar == session.State.Calendar && state.ActiveSeatIndex == session.State.ActiveSeatIndex && !session.IsGameOver)
                throw new InvalidOperationException($"Observer made no progress in round {round} at {state.ActiveNationId}.");
        }
    }
}
