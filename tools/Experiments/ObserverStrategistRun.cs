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
        var player = options.Get("player") ?? "strategist";
        var reserve = player switch
        {
            "strategist-reserve" => RecruitmentReserve.CityLoss,
            "strategist-surplus" => RecruitmentReserve.CityLossAfterSurplus,
            "strategist-pressure" => RecruitmentReserve.UnderPressure,
            "strategist-defence" => RecruitmentReserve.ProtectDefence,
            _ => RecruitmentReserve.None,
        };
        // Keep the original v4 experiment reproducible when no general is specified.
        var battles = options.Get("battles") ?? (player == "strategist-v4" ? "focus-v2" : "focus-v3");
        if (battles is not ("instant" or Runner.ComputerGenerals or "focus-v2" or "focus-v3"))
            throw new ArgumentException("--battles requires instant, computer-generals, focus-v2 or focus-v3.");
        var compatible = player switch
        {
            "strategist" => true,
            "strategist-v3" => battles is "focus-v2" or "focus-v3",
            _ when reserve != RecruitmentReserve.None => battles == "focus-v3" && !options.LegacyPeace && options.Get("information") == "player",
            "strategist-conservative" or "strategist-guarded" => battles == "focus-v3",
            "strategist-v4" => battles == "focus-v2",
            _ => false,
        };
        if (!compatible)
            throw new ArgumentException($"Unsupported observer pairing: {player} with {battles}.");
        var preservation = player switch
        {
            "strategist-conservative" => ArmyPreservation.Conservative,
            "strategist-guarded" => ArmyPreservation.Guarded,
            _ => ArmyPreservation.Standard,
        };
        var resolved = Runner.Resolve(options.Get("scenario") ?? "classical-mediterranean");
        var scenario = resolved.Scenario with
        {
            Seats = ValueList.From(resolved.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        var computerBattles = options.ComputerBattles(battles == "instant" ? "formula" : "map");
        var repeatTurn = options.RepeatTurn ?? false;
        var legacyPeace = options.LegacyPeace;
        if (legacyPeace && computerBattles != "map") throw new ArgumentException("Legacy peace requires map battles.");
        var campaignOnly = options.Get("information") == "campaign";
        var playerReports = campaignOnly || options.PlayerReports;
        var battleReports = playerReports && !campaignOnly;
        GameSession Create() => new(resolved.World, resolved.Ruleset, scenario, seedOverride: seed)
        {
            ComputerBattles = computerBattles == "map" ? ComputerBattleMode.Map : ComputerBattleMode.Formula,
            RepeatInterruptedTurn = repeatTurn,
            LegacyMapPeace = legacyPeace,
            ObserverTacticalBattles = battles != "instant",
            StrategistImprovedGeneral = battles is "focus-v2" or "focus-v3",
            StrategistTacticalPolicy = battles == "focus-v3" ? new FocusV3(battleReports)
                : battleReports && battles == "focus-v2" ? new ImprovedComputerGeneral(true) : null,
        };
        var candidate = player == "strategist-v4";
        var session = Create();
        var pending = new List<string>();
        var verification = options.Get("verify-orders");
        using var journal = verification is null ? null : new StreamWriter(new FileStream(verification, FileMode.CreateNew));
        var replay = verification is null ? null : Create();
        replay?.SetObserverStrategist(nation, submit =>
        {
            foreach (var line in pending) submit(line);
        });
        using var trace = options.Get("staging-trace") is { } tracePath
            ? new StreamWriter(new FileStream(tracePath, FileMode.CreateNew)) : null;
        using var reasons = options.Get("trace") is { } reasonsPath
            ? new StreamWriter(new FileStream(reasonsPath, FileMode.CreateNew)) : null;
        var decisions = new List<StagingDecision>();
        var recruits = new List<IC2.Engine.Recruitment.Commands.RecruitMobilized>();
        ObserverStrategist.Attach(session, nation, reinforcements: candidate,
            recordOrder: replay is null ? null : pending.Add, preservation: preservation, playerReports: playerReports,
            campaignOnly: campaignOnly, observeStaging: trace == null ? null : decisions.Add,
            observeRecruit: trace == null ? null : recruits.Add, trace: reasons, recruitmentReserve: reserve);
        var path = options.Need("out");
        using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
        var strategist = preservation switch
        {
            ArmyPreservation.Conservative => "3-conservative",
            ArmyPreservation.Guarded => "3-guarded",
            _ when reserve == RecruitmentReserve.CityLoss => "3-reserve",
            _ when reserve == RecruitmentReserve.CityLossAfterSurplus => "3-surplus",
            _ when reserve == RecruitmentReserve.UnderPressure => "3-pressure",
            _ when reserve == RecruitmentReserve.ProtectDefence => "3-defence",
            _ => candidate ? "4" : ObserverStrategist.UsesV3(session) ? "3" : "2",
        };
        var header = Json.Compact(new
        {
            scenario = scenario.Id, nation, seed, strategist, guard = battles == "focus-v3" && !legacyPeace, battles, computerBattles, repeatTurn,
            mapPeace = legacyPeace ? "legacy" : "auto", information = playerReports ? "player" : "full",
            battleInformation = battleReports ? "player" : "full",
            engine = Identity.Engine(),
        });
        output.WriteLine(header);
        journal?.WriteLine(header);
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
                journal?.WriteLine(report);
                Console.WriteLine(report);
                return 0;
            }

            var turn = session.Submit("observer-step");
            if (reasons != null && session.IsGameOver)
                foreach (var line in turn.Lines) reasons.WriteLine($"  terminal: {line}");
            if (trace != null)
            {
                if (state.ActiveNationId == nation)
                {
                    var own = session.State.NationById(nation)!;
                    var readyAt = IC2.Engine.Recruitment.MobilizationReadiness.MinStateCode(
                        own.Control, session.Ruleset.Recruitment, session.Ruleset.Flags.SeatAsymmetry);
                    var ready = own.RecruitmentSlots.Where(slot => slot.StateCode >= readyAt)
                        .GroupBy(slot => slot.TargetCityId).ToDictionary(g => g.Key, g => g.Count());
                    trace.WriteLine(Json.Compact(new { round, decisions, ready,
                        collected = recruits.Select(r => new { r.CityId, r.ArmyId }),
                        armies = session.State.Armies.Where(a => a.Nation == nation).Select(a => a.Id) }));
                    decisions.Clear();
                    recruits.Clear();
                }
                else
                {
                    foreach (var battle in turn.ObserverBattles)
                        if (battle.Report.LoserNationId == nation && battle.After.ArmyById(battle.Report.LoserArmyId) is null)
                            trace.WriteLine(Json.Compact(new { round, destroyed = battle.Report.LoserArmyId,
                                enemy = battle.Report.WinnerNationId }));
                }
            }
            if (replay is not null)
            {
                // Both games advance one seat. The second runs only the recorded
                // commands, with its own AI opponents, battles and random streams.
                var repeated = replay.Submit("observer-step");
                var hash = GameStateHash.Compute(session.State);
                if (GameStateHash.Compute(replay.State) != hash || replay.IsGameOver != session.IsGameOver
                    || !turn.Lines.SequenceEqual(repeated.Lines))
                    throw new DivergedException($"observer round {round}, seat {state.ActiveNationId}");
                journal!.WriteLine(Json.Compact(new { round, seat = state.ActiveNationId, commands = pending, hash }));
                pending.Clear();
            }
            fieldBattles += turn.ObserverBattles.Count;
            orders += turn.Lines.Count(line => line.StartsWith("> ", StringComparison.Ordinal) && line != "> observer-step");
            if (state.Calendar == session.State.Calendar && state.ActiveSeatIndex == session.State.ActiveSeatIndex && !session.IsGameOver)
                throw new InvalidOperationException($"Observer made no progress in round {round} at {state.ActiveNationId}.");
        }
    }
}
