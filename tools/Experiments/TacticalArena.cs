using System.Globalization;
using IC2.Engine.Battle;
using IC2.Engine.Battle.Commands;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Engine.Strength;

namespace IC2.Experiments;

/// <summary>A controlled field battle through the production tactical driver and instant resolver.</summary>
public static partial class TacticalArena
{
    private const string AttackerId = "arena-attacker";
    private const string DefenderId = "arena-defender";
    private const int Morale = 70;
    private const int DefenderPower = 4200;
    private const int ScaleLimit = 10000;
    private const int Quality = 5;

    private static readonly string[] Mixed =
        ["light_infantry", "heavy_infantry", "archers", "light_cavalry",
         "heavy_cavalry", "heavy_infantry", "light_infantry", "archers"];
    private static readonly IReadOnlyDictionary<string, string[]> Profiles = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["mixed"] = Mixed,
        ["heavy-infantry"] = Enumerable.Repeat("heavy_infantry", 8).ToArray(),
        ["archer"] = Enumerable.Repeat("archers", 8).ToArray(),
        ["mercenary"] = ["light_infantry", "light_cavalry", "light_cavalry", "light_cavalry",
            "heavy_cavalry", "archers", "archers", "archers"],
    };

    private static readonly int[] Ratios = [50, 75, 100, 150, 200];
    private static readonly (string Name, ulong[] Seeds)[] Splits =
        [("development", [220701, 220702, 220703, 220704]),
         ("evaluation", [220751, 220752, 220753, 220754, 220755, 220756, 220757, 220758])];

    private static readonly Lazy<ResolvedScenario> Source = new(() => Runner.Resolve("classical-mediterranean"));
    private static readonly Lazy<GameState> Opening = new(() =>
    {
        var source = Source.Value;
        var scenario = source.Scenario with
        {
            Seats = ValueList.From(source.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        return GameStateFactory.CreateInitial(source.World, source.Ruleset, scenario);
    });

    public sealed record Match(string Split, ulong Seed, string Attacker, string Defender, int RatioPercent);
    public sealed record Conditions(Match Match, int AttackerPower, int DefenderPower, int AttackerStart, int DefenderStart);
    public sealed record Result(Conditions Conditions, string Outcome, int? AttackerLost, int? DefenderLost,
        int? HalfRounds, string? FinalStateHash);

    public static IEnumerable<Match> Schedule(string split)
    {
        if (split != "all" && !Splits.Any(item => item.Name == split))
            throw new ArgumentException("Choose split all, development or evaluation.");

        foreach (var (name, seeds) in Splits.Where(item => split == "all" || item.Name == split))
        foreach (var attacker in Profiles.Keys)
        foreach (var defender in Profiles.Keys)
        foreach (var ratio in Ratios)
        foreach (var seed in seeds)
            yield return new Match(name, seed, attacker, defender, ratio);
    }

    public static GameState Prepare(Match match)
    {
        var ruleset = Source.Value.Ruleset;
        var attacker = Army(AttackerId, "rome", 101, 43, Calibrate(match.Attacker, DefenderPower * match.RatioPercent / 100, ruleset));
        var defender = Army(DefenderId, "carthage", 101, 44, Calibrate(match.Defender, DefenderPower, ruleset));
        return Opening.Value with
        {
            RandomSeed = match.Seed,
            ActiveSeatIndex = Opening.Value.TurnOrder.ToList().IndexOf("rome"),
            Armies = ValueList.From(new[] { attacker, defender }),
            Fleets = ValueList<FleetState>.Empty,
        };
    }

    private static ArmyState Army(string id, string nation, int x, int y, ValueList<UnitSlot> units) =>
        new(id, nation, x, y, Moves: 10, Morale, Money: 0, SupplyTons: units.Sum(unit => unit.Troops) / 100,
            CoveredTileCode: null, AboardFleetId: null, units);

    private static ValueList<UnitSlot> Calibrate(string profile, int power, Ruleset ruleset)
    {
        var types = Profiles[profile];
        UnitSlot[] AtScale(int scale) => types.Select((id, index) =>
        {
            var size = ruleset.UnitTypeById(id)!.StandardBattalionSize;
            return new UnitSlot(profile == "mercenary" ? 11 : 0, id, Math.Max(1, size * scale / ScaleLimit), Quality, $"Arena {index + 1}");
        }).ToArray();

        // Find the smallest common fraction of standard battalion sizes which reaches the target.
        var lower = 1;
        var upper = ScaleLimit;
        while (lower < upper)
        {
            var middle = (lower + upper) / 2;
            if (ArmyPower.Compute(AtScale(middle), Morale, ruleset) < power)
                lower = middle + 1;
            else
                upper = middle;
        }

        var units = AtScale(lower);
        if (ArmyPower.Compute(units, Morale, ruleset) != power)
            throw new InvalidOperationException($"Profile '{profile}' cannot reach exact baseline power {power}.");
        return ValueList.From(units);
    }

    private static Conditions Describe(Match match, GameState game, Ruleset ruleset)
    {
        var attacker = game.ArmyById(AttackerId)!;
        var defender = game.ArmyById(DefenderId)!;
        return new Conditions(match, ArmyPower.Compute(attacker.Units, attacker.Morale, ruleset),
            ArmyPower.Compute(defender.Units, defender.Morale, ruleset), attacker.TotalTroops, defender.TotalTroops);
    }

    public static Result PlayTactical(Match match, GameState game, ITacticalGeneral attacker, ITacticalGeneral defender, int limit) =>
        PlayTactical(match, game, attacker, defender, limit, out _);

    private static Result PlayTactical(Match match, GameState game, ITacticalGeneral attacker, ITacticalGeneral defender,
        int limit, out GameState? after)
    {
        after = null;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var ruleset = Source.Value.Ruleset;
        var conditions = Describe(match, game, ruleset);
        var context = TacticalContext.From(ruleset);
        var draws = new RngBattleDraws(SplitMix64Rng.ForStream(game.RandomSeed,
            TacticalBattleSession.StreamKey(AttackerId, DefenderId, game.Calendar.TurnIndex)));
        var spent = game with
        {
            Armies = ValueList.From(game.Armies.Select(army => army.Id == AttackerId ? army with { Moves = 0 } : army)),
        };
        var start = TacticalCopyIn.Start(spent, AttackerId, DefenderId, context, draws);
        var generals = new SideGenerals(attacker, defender);
        TacticalBattleState end;
        try
        {
            end = TacticalDriver.Run(start.Battle, context, draws, generals, limit);
            // In the field study the driver yields at the human seat, just as in campaigns.
            while (!end.IsOver)
            {
                if (generals.HalfRounds >= limit)
                    throw new TacticalAutomationLimitException(limit);
                var played = end.Placed ? generals.Move(end, context, draws) : generals.Place(end, context, draws);
                end = TacticalDriver.Run(TacticalHalfRound.End(played, context, draws), context, draws,
                    generals, limit - generals.HalfRounds);
            }
        }
        catch (TacticalAutomationLimitException)
        {
            return new Result(conditions, "watchdog", null, null, generals.HalfRounds, null);
        }

        var result = TacticalWriteBack.Apply(start.Game, end, context, draws, NullEventSink.Instance);
        after = result.Game;
        var side = result.Report.WinnerSide == TacticalBattleState.AttackerSide ? "attacker" : "defender";
        return Measure(conditions, side, result.Game, generals.HalfRounds);
    }

    public static Result PlayInstant(Match match, GameState game)
    {
        var source = Source.Value;
        var rng = SplitMix64Rng.ForStream(game.RandomSeed, CommandDispatcher.StreamNameFor("battle.attack-army"));
        var result = InstantBattleResolver.ResolveField(game, AttackerId, DefenderId, source.Ruleset, source.World, rng, NullEventSink.Instance);
        return Measure(Describe(match, game, source.Ruleset), result.Result.AttackerWon ? "attacker" : "defender", result.State, null);
    }

    private static Result Measure(Conditions conditions, string winner, GameState state, int? halfRounds) =>
        new(conditions, winner, conditions.AttackerStart - (state.ArmyById(AttackerId)?.TotalTroops ?? 0),
            conditions.DefenderStart - (state.ArmyById(DefenderId)?.TotalTroops ?? 0), halfRounds, GameStateHash.Compute(state));

    private sealed class SideGenerals(ITacticalGeneral attacker, ITacticalGeneral defender) : ITacticalGeneral
    {
        public int HalfRounds { get; private set; }

        public TacticalBattleState Place(TacticalBattleState state, TacticalContext context, IBattleDraws draws)
        {
            HalfRounds++;
            return ForSide(state).Place(state, context, draws);
        }

        public TacticalBattleState Move(TacticalBattleState state, TacticalContext context, IBattleDraws draws)
        {
            HalfRounds++;
            return ForSide(state).Move(state, context, draws);
        }

        private ITacticalGeneral ForSide(TacticalBattleState state) =>
            state.SideToMove == TacticalBattleState.AttackerSide ? attacker : defender;
    }

    internal static int Run(Options options)
    {
        var split = options.Get("split") ?? "all";
        var schedule = Schedule(split).ToArray();
        var attacker = options.Get("attacker") ?? "computer";
        var defender = options.Get("defender") ?? "computer";
        var makeAttacker = GeneralFactory(attacker);
        var makeDefender = GeneralFactory(defender);
        var limit = int.Parse(options.Get("limit") ?? "400", CultureInfo.InvariantCulture);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var folder = options.Need("out");
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new ArgumentException("Choose an empty arena output directory.");

        Directory.CreateDirectory(folder);
        var world = Source.Value.World;
        File.WriteAllText(Path.Combine(folder, "arena.json"), Json.Indented(new
        {
            FormatVersion = 1,
            Scenario = Source.Value.Scenario.Id,
            Ruleset = Source.Value.Ruleset.Id,
            Board = new { Source.Value.Ruleset.Combat.Tactical.BoardWidth, Source.Value.Ruleset.Combat.Tactical.BoardHeight },
            Engine = Identity.Engine(),
            Inputs = Identity.Inputs(Source.Value.Scenario.Id, world.Id, Source.Value.Ruleset.Id),
            Attacker = attacker,
            Defender = defender,
            HalfRoundLimit = limit,
            Morale,
            Quality,
            DefenderPower,
            Ratios,
            Profiles,
            Splits = Splits.ToDictionary(item => item.Name, item => item.Seeds),
            Split = split,
            Cases = schedule.Length,
        }));

        using var tacticalFile = new StreamWriter(Path.Combine(folder, "tactical.jsonl")) { AutoFlush = true, NewLine = "\n" };
        using var instantFile = new StreamWriter(Path.Combine(folder, "instant.jsonl")) { AutoFlush = true, NewLine = "\n" };
        var tactical = new List<Result>();
        var instant = new List<Result>();
        foreach (var match in schedule)
        {
            var start = Prepare(match);
            var expected = PlayInstant(match, start);
            instantFile.WriteLine(Json.Compact(expected));
            instant.Add(expected);
            var actual = PlayTactical(match, start, makeAttacker(), makeDefender(), limit);
            tacticalFile.WriteLine(Json.Compact(actual));
            tactical.Add(actual);
        }

        var summary = "## Tactical\n\n" + Table(tactical) + "\n## Instant\n\n" + Table(instant);
        File.WriteAllText(Path.Combine(folder, "summary.md"), summary);
        Console.Write(summary);
        return 0;
    }

    private static Func<ITacticalGeneral> GeneralFactory(string name) => name switch
    {
        "computer" => () => new ComputerGeneral(),
        "focus" => () => new FocusGeneral(),
        "focus-v2" => () => new FocusGeneral(versionTwo: true),
        "focus-v3" => () => new FocusV3(),
        "pass" => () => NullTacticalGeneral.Instance,
        _ => throw new ArgumentException($"Unknown arena general '{name}'."),
    };

    private static string Table(IEnumerable<Result> results)
    {
        var lines = new List<string>
        {
            "| Split | Attacker / defender power | Attacker wins | Defender wins | Watchdog | Mean attacker lost | Mean defender lost |",
            "| --- | ---: | ---: | ---: | ---: | ---: | ---: |",
        };
        foreach (var group in results.GroupBy(r => (r.Conditions.Match.Split, r.Conditions.Match.RatioPercent)))
        {
            var finished = group.Where(r => r.AttackerLost.HasValue).ToArray();
            var attackerLoss = finished.Length == 0 ? "—" : $"{finished.Average(r => r.AttackerLost):F0}";
            var defenderLoss = finished.Length == 0 ? "—" : $"{finished.Average(r => r.DefenderLost):F0}";
            var attempts = group.Count();
            var wins = group.Count(r => r.Outcome == "attacker");
            var defenderWins = group.Count(r => r.Outcome == "defender");
            lines.Add($"| {group.Key.Split} | {group.Key.RatioPercent / 100m:F2} | {wins}/{attempts} ({(double)wins / attempts:P1}) "
                + $"| {defenderWins}/{attempts} ({(double)defenderWins / attempts:P1}) "
                + $"| {attempts - wins - defenderWins} | {attackerLoss} | {defenderLoss} |");
        }

        return string.Join('\n', lines) + "\n";
    }
}
