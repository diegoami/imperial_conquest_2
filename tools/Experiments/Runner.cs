using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IC2.Engine.Ai;
using IC2.Engine.Battle;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Persistence;

namespace IC2.Experiments;

/// <summary>The first place where a replay is not the record.</summary>
public sealed class DivergedException(string message) : Exception(message);

/// <summary>Plays a setup, live or from its record, and hands every finished round to the caller.</summary>
public static class Runner
{
    public const string AiController = "ai";
    public const string SeatController = "external";
    public const string HumanSeatGeneral = "human-seat-general";
    public const string ComputerGenerals = "computer-generals";

    private static readonly Lazy<GameDataRepository> LazyData = new(() => GameDataRepository.Load(Path.Combine(Identity.Root, "data")));

    public static ResolvedScenario Resolve(string scenarioId) => LazyData.Value.Resolve(scenarioId);

    /// <summary>All seats, the designated one too, are played by the engine's AI through <see cref="AiGameRunner"/>.</summary>
    public static Result Production(Setup setup, Action<RoundRow> onRound)
    {
        var game = Resolve(setup.ScenarioId);
        var scenario = game.Scenario with
        {
            Seats = ValueList.From(game.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        Ledger? ledger = null;
        var done = false;
        // A round is at most one turn of every seat, so this many turns reach the round cap; the callback stops the game there.
        var cap = checked(setup.RoundCap * scenario.Seats.Count);
        try
        {
            AiGameRunner.Run(game.World, game.Ruleset, scenario, setup.Seed, cap, step =>
            {
                if (ledger is null)
                {
                    ledger = new Ledger(setup.Seat, step.Before, game.Ruleset, scenario, external: false);
                    onRound(ledger.Rows[0]);
                }

                foreach (var decided in step.Events.OfType<AiTurnDecided>().Where(_ => step.SeatId == setup.Seat))
                {
                    ledger.Orders(decided.CommandsIssued - decided.CommandsRejected, decided.CommandsRejected, "ai");
                }

                ledger.Step(step.After, Fights(step.Events), 1);
                if (step.After.Calendar.TurnIndex != step.Before.Calendar.TurnIndex)
                {
                    onRound(ledger.EndRound());
                    if (ledger.Round >= setup.RoundCap)
                    {
                        done = true;
                        throw new CapReached();
                    }
                }
            });
        }
        catch (CapReached)
        {
        }

        return ledger!.Finish(ledger.Verdict.IsGameOver ? "the game ended" : done ? "round cap" : "turn cap");
    }

    /// <summary>The designated seat is external: a programmed player gives its orders through the host, which journals them.</summary>
    public static Result Play(Setup setup, IPlayer player, string dataDirectory, Action<RoundRow> onRound, bool playerReports = false)
    {
        var campaign = new Campaign(setup, dataDirectory, onRound)
        {
            FieldTrace = !playerReports && setup.Battles == "focus-v2" ? (player as Strategist)?.Trace : null,
        };
        var seat = new Seat(playerReports ? new StrategistReads(() => campaign.Snapshot, setup.Seat, true) : campaign.Host, Campaign.Token, setup.Seat, (verb, arguments) =>
            verb == "end" ? throw new InvalidOperationException("The runner ends the turn.") : campaign.Order(verb, arguments));
        if (setup.Battles == HumanSeatGeneral)
        {
            if (player is not Strategist strategist)
                throw new ArgumentException("The human-seat general experiment requires Strategist.");
            campaign.SetPeacePolicy((opponent, unity) => strategist.AcceptBattlePeace(opponent, playerReports ? StrategistReads.Unity(unity) : unity));
        }
        if (setup.Battles is "tactical" or "focus-v2" or HumanSeatGeneral)
            campaign.FightOpenBoards();
        while (campaign.Goes(setup.RoundCap))
        {
            player.Turn(seat);
            if (campaign.Goes(setup.RoundCap) && campaign.Order("end", null) is { Accepted: false } refused)
            {
                throw new InvalidOperationException($"The turn could not be ended: {refused.Code} {refused.Message}");
            }
        }

        return campaign.Finish();
    }

    /// <summary>Gives the journalled orders again from the opening and compares every result with the record.</summary>
    public static Result Replay(Setup setup, IReadOnlyList<JournalEntry> journal, int? alter, Action<RoundRow> onRound,
        Action<GameState, int, JournalEntry>? onFrame = null)
    {
        var campaign = new Campaign(setup, null, onRound);
        var opening = journal.FirstOrDefault(entry => entry.Kind == "campaign_started")
            ?? throw new DivergedException("the journal has no opening");
        campaign.Expect("the opening", opening.StateHash, campaign.StateHash);
        onFrame?.Invoke(campaign.State, 0, opening);
        if (alter is not null && journal.All(entry => entry.Seq != alter || !entry.HasLine || !Regex.IsMatch(entry.Line!, @"\d+$")))
        {
            throw new ArgumentException($"There is no order at seq {alter} that ends in a number, so it cannot be altered.");
        }

        foreach (var entry in journal)
        {
            if (entry.Kind == "refused" && entry.Actor == setup.Seat)
            {
                campaign.Ledger.Orders(0, 1, entry.Code ?? "refused");
            }

            if (!entry.HasLine)
            {
                continue;
            }

            if (entry.Actor != setup.Seat)
            {
                throw new ArgumentException("Only a record of one external seat can be verified.");
            }

            var line = entry.Seq == alter
                ? Regex.Replace(entry.Line!, @"\d+$", number => (int.Parse(number.Value) + 1).ToString())
                : entry.Line!;
            // The answer belongs to this battle, before the next computer pass.
            var answer = setup.Battles == HumanSeatGeneral && line == "battle general on"
                ? entry.Lines?.SingleOrDefault(text => text.StartsWith("Battle peace ", StringComparison.Ordinal))
                : null;
            if (setup.Battles == HumanSeatGeneral && line == "battle general on")
                campaign.SetPeacePolicy((opponent, _) => answer switch
                {
                    var yes when yes == $"Battle peace {opponent} yes" => true,
                    var no when no == $"Battle peace {opponent} no" => false,
                    _ => throw new DivergedException($"seq {entry.Seq}: missing battle peace decision for {opponent}"),
                });
            var outcome = campaign.Line(line);
            if (answer != null && !outcome.Lines.Contains(answer))
                throw new DivergedException($"seq {entry.Seq}: expected {answer}");
            var where = $"seq {entry.Seq} (round {campaign.Ledger.Round}, {entry.Verb})";
            campaign.Expect(where, (entry.Seq, entry.Accepted, entry.Code, entry.StateHash), (outcome.Seq, outcome.Accepted, outcome.Code, outcome.StateHash!));
            onFrame?.Invoke(campaign.State, campaign.Ledger.Round, entry);
        }

        return campaign.Finish();
    }

    private static IEnumerable<Fight> Fights(IEnumerable<IC2.Engine.Core.DomainEvent> events) =>
        events.OfType<BattleResolved>().Where(e => e.Result.Kind != BattleKind.Naval).Select(e => new Fight(
            e.Result.AttackerNationId, e.Result.DefenderNationId, e.Result.WinnerNationId, e.Result.Kind == BattleKind.Siege));

    private sealed class CapReached : Exception;

    private sealed class Campaign
    {
        public const string Token = "experiment-seat-token-0123456789";

        private readonly Setup _setup;
        private readonly CampaignHost _campaign;
        private readonly Action<RoundRow> _onRound;
        private readonly HashSet<string> _cities;

        public Campaign(Setup setup, string? dataDirectory, Action<RoundRow> onRound)
        {
            var mode = setup.Battles switch
            {
                "instant" => HumanBattleMode.Instant,
                ComputerGenerals => HumanBattleMode.ComputerGenerals,
                "tactical" or "focus-v2" or HumanSeatGeneral => HumanBattleMode.Tactical,
                _ => throw new ArgumentException("Experiments require instant, computer-generals, tactical, focus-v2, or human-seat-general battles."),
            };

            (_setup, _onRound) = (setup, onRound);
            var game = Resolve(setup.ScenarioId);
            Host = new GameHost(LazyData.Value, dataDirectory);
            var info = Host.CreateCampaignAsync(
                new CampaignOptions(
                    setup.ScenarioId, setup.Seed, new Dictionary<string, SeatKind> { [setup.Seat] = SeatKind.Llm }, mode,
                    LlmTurnTimeoutSeconds: null, ComputerBattles: setup.ComputerBattles switch
                    {
                        "formula" => ComputerBattleMode.Formula, "map" => ComputerBattleMode.Map, _ => null,
                    }, RepeatInterruptedTurn: setup.RepeatTurn, LegacyMapPeace: setup.MapPeace == "legacy"),
                new Dictionary<string, string> { [setup.Seat] = Token }, CancellationToken.None).GetAwaiter().GetResult();
            _campaign = Host.Campaign(info.CampaignId);
            _cities = _campaign.Snapshot.State.Cities.Select(city => city.Id).ToHashSet(StringComparer.Ordinal);
            Ledger = new Ledger(setup.Seat, _campaign.Snapshot.State, game.Ruleset, game.Scenario, external: true);
            onRound(Ledger.Rows[0]);
        }

        public GameHost Host { get; }

        public TextWriter? FieldTrace { get; init; }

        public Ledger Ledger { get; }

        public string StateHash => _campaign.StateHash;

        public CampaignSnapshot Snapshot => _campaign.Snapshot;
        public GameState State => _campaign.Snapshot.State;

        public bool Goes(int cap) => !_campaign.Snapshot.IsGameOver && !Ledger.SeatLost && Ledger.Round < cap;

        public void SetPeacePolicy(Func<string, int, bool> decide) => _campaign.BattlePeaceDecision = decide;

        public OrderOutcome Order(string verb, JsonObject? arguments)
        {
            var outcome = Take(() => _campaign.SubmitOrderAsync(_setup.Seat, verb, arguments, null).GetAwaiter().GetResult());
            if (_setup.Battles is "tactical" or "focus-v2" or HumanSeatGeneral)
            {
                FightOpenBoards();
            }
            return outcome;
        }

        public void FightOpenBoards()
        {
            BattleView Read() => Host.Battle(Token);
            while (Read() is { Open: true } board)
            {
                if (_setup.Battles == HumanSeatGeneral)
                {
                    if (Battle("general_on", null) is { Accepted: false } rejected)
                        throw new InvalidOperationException($"Computer general: {rejected.Message}");
                    continue;
                }

                if (board.HalfRound > 400)
                    throw new TacticalAutomationLimitException(400);
                bool SameBoard(BattleView next) => next.Open && next.AttackerArmyId == board.AttackerArmyId
                    && next.DefenderArmyId == board.DefenderArmyId && next.HalfRound == board.HalfRound;
                void Give(string action, JsonObject? arguments)
                {
                    if (Battle(action, arguments) is { Accepted: false } refusal)
                        throw new InvalidOperationException($"Focus {action}: {refusal.Message}");
                }

                IReadOnlyList<BattleUnitView> ReadUnits()
                {
                    var next = Read();
                    if (!SameBoard(next)) return [];
                    if (_setup.Information != "player") return next.Units;
                    return next.Units.Select(u => u.Nation == _setup.Seat
                        ? u with { Morale = BattleSight.OwnMorale(u.Morale) }
                        : u with { Quality = BattleSight.EnemyQuality, Morale = BattleSight.EnemyMorale, Moves = 0 }).ToArray();
                }

                new FocusGeneral(_setup.Battles == "focus-v2").Play(board.Placement != null, board.AttackerNationId == _setup.Seat,
                    board.HalfRound, board.Width, board.Height, board.HomeRows,
                    ReadUnits,
                    order => Give(order.Action, order.Arguments));
                if (SameBoard(Read()))
                    Give("end", null);
            }
        }

        private OrderOutcome Battle(string action, JsonObject? arguments) =>
            Take(() => Host.SubmitBattleOrderAsync(Token, action, arguments, null, CancellationToken.None).GetAwaiter().GetResult());

        public OrderOutcome Line(string line)
        {
            if (!line.StartsWith("battle ", StringComparison.Ordinal))
                return Take(() => _campaign.SubmitLineAsync(_setup.Seat, line).GetAwaiter().GetResult());

            var words = line.Split(' ');
            return words[1] switch
            {
                "general" when line == "battle general on" && _setup.Battles == HumanSeatGeneral => Battle("general_on", null),
                "end" => Battle("end", null),
                "place" or "move" or "shoot" or "attack" => Battle(words[1],
                    new FocusGeneral.Order(words[1], int.Parse(words[2]), int.Parse(words[3]),
                        words.Length > 4 ? int.Parse(words[4]) : 0).Arguments),
                _ => throw new ArgumentException($"Unsupported battle line: {line}"),
            };
        }

        public void Expect<T>(string where, T recorded, T now)
        {
            if (!EqualityComparer<T>.Default.Equals(recorded, now))
            {
                throw new DivergedException($"{where}: recorded {recorded}, now {now}");
            }
        }

        public Result Finish() => Ledger.Finish(
            Ledger.Verdict.IsGameOver ? "the game ended" : Ledger.SeatLost || _campaign.Snapshot.IsGameOver ? "the seat fell"
            : Ledger.Round >= _setup.RoundCap ? "round cap" : "the record ends here");

        private OrderOutcome Take(Func<OrderOutcome> give)
        {
            var before = _campaign.Snapshot;
            var outcome = give();
            Ledger.Orders(outcome.Accepted ? 1 : 0, outcome.Accepted ? 0 : 1, outcome.Code ?? "refused");
            var after = _campaign.Snapshot;
            if (after.Seq == before.Seq)
            {
                return outcome;
            }

            // A defender can interrupt the AI lap several times. Close the round only on return.
            if (outcome is { Accepted: true, Verb: "end" })
                _ending = before.State;
            var ended = _ending != null && after.OpenBattle == null;
            var turns = 0;
            if (ended)
            {
                // A normal end has a complete seat list. A suspended end recorded only the prefix.
                turns = outcome.Verb == "end"
                    ? 1 + _campaign.Journal.Last(entry => entry.Seq == after.Seq && entry.HasLine).ComputerSeatsPlayed!
                        .Count(nation => before.State.NationById(nation) is { Eliminated: false })
                    : TurnsPlayed(_ending!, after.State.ActiveNationId);
            }
            var fights = Fights(outcome.Seq, before.State, outcome.Accepted).ToList();
            // The tactical write-back supplies a report, without the instant battle.resolved event.
            if (before.OpenBattle is { } board && outcome.Lines.Contains("Battle ended."))
            {
                var attacker = board.AttackerNationId;
                var defender = board.DefenderNationId;
                var report = outcome.Lines.SkipWhile(line => line != "Battle ended.").Skip(1).First();
                bool Won(string id)
                {
                    var name = before.State.NationById(id)?.Name ?? id;
                    return report.StartsWith($"{name}'s army defeats ", StringComparison.Ordinal)
                        || report.EndsWith($"; {name}'s army holds.", StringComparison.Ordinal);
                }
                var winner = Won(attacker) ? attacker : Won(defender) ? defender : throw new InvalidOperationException(report);
                fights.Add(new Fight(attacker, defender, winner, false));
                if (FieldTrace != null)
                {
                    // Tactical copies change on the board. The army rows still hold
                    // the opening roster and include the Computer copy-in bonus.
                    var attack = attacker == _setup.Seat;
                    var left = ReadViews.Force(before, board.AttackerArmyId)!;
                    var right = ReadViews.Force(before, board.DefenderArmyId)!;
                    FieldTrace.WriteLine("field " + Json.Compact(new
                    {
                        outcome.Seq, Attack = attack, Won = winner == _setup.Seat,
                        Own = attack ? left : right, Enemy = attack ? right : left,
                    }));
                }
            }
            Ledger.Step(after.State, fights, turns);
            if (ended)
            {
                _ending = null;
                _onRound(Ledger.EndRound());
            }

            return outcome;
        }

        private GameState? _ending;

        private int TurnsPlayed(GameState before, string active)
        {
            var order = before.TurnOrder;
            var start = order.ToList().IndexOf(_setup.Seat);
            return 1 + Enumerable.Range(1, order.Count).Select(i => order[(start + i) % order.Count])
                .TakeWhile(id => id != active).Count(id => before.NationById(id) is { Eliminated: false });
        }

        private IEnumerable<Fight> Fights(int seq, GameState before, bool dispatched) => _campaign.Events(_setup.Seat, seq - 1, includeNews: false).Events
            .Where(e => e.Kind == "battle.resolved" && before.FleetById(e.Properties["attackerId"]) is null)
            .Select(e => new Fight(
                e.Properties["attackerNationId"], e.Properties["defenderNationId"], e.Properties["winnerNationId"], _cities.Contains(e.Properties["defenderId"])))
            .Concat((dispatched ? _campaign.LastAutomaticFieldBattles : []).Select(battle =>
            {
                var report = battle.Report;
                var attackerWon = report.WinnerSide == TacticalBattleState.AttackerSide;
                return new Fight(attackerWon ? report.WinnerNationId : report.LoserNationId,
                    attackerWon ? report.LoserNationId : report.WinnerNationId, report.WinnerNationId, false);
            }));
    }
}
