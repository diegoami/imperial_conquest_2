using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Model;

namespace IC2.Experiments;

public static partial class TacticalArena
{
    // Mix understrength, newly raised and veteran armies. Include skewed forces,
    // small recruiting parties and near-mirrors, not just fixed eight-unit armies.
    internal static int FocusTraining(Options options)
    {
        var evaluation = options.Need("split") switch
        {
            "development" => false, "evaluation" => true,
            _ => throw new ArgumentException("Choose development or evaluation."),
        };
        var general = options.Get("general") ?? "focus-v2";
        var seed = general switch
        {
            "focus-v2" => evaluation ? 5713001 : 5712001,
            "focus-v3" => evaluation ? 5913001 : 5912001,
            _ => throw new ArgumentException("Choose focus-v2 or focus-v3."),
        };
        var random = new Random(seed);
        var rules = Source.Value.Ruleset;
        string[] types = ["light_infantry", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry"];
        ArmyState Raise(bool left, int count)
        {
            var quality = random.Next(2, 9);
            var bias = random.Next(types.Length);
            var fill = random.Next(20, 101);
            var units = Enumerable.Range(0, count).Select(i =>
            {
                var type = types[random.Next(3) == 0 ? bias : random.Next(types.Length)];
                var troops = rules.UnitTypeById(type)!.StandardBattalionSize * random.Next(10, fill + 30) / 100;
                return new UnitSlot(0, type, troops, Math.Clamp(quality + random.Next(-2, 3), 1, 9), $"Unit {i}");
            }).ToArray();
            var size = units.Sum(u => u.Troops);
            var cap = rules.ArmyManagement.MaxTroopsPerArmy;
            if (size > cap)
                units = units.Select(u => u with { Troops = (int)((long)u.Troops * cap / size) }).ToArray();
            return Army(left ? AttackerId : DefenderId, left ? "rome" : "carthage",
                101, left ? 43 : 44, ValueList.From(units)) with { Morale = random.Next(51, 76) };
        }

        using var output = new StreamWriter(new FileStream(options.Need("out"), FileMode.CreateNew));
        // Generate in seed order, then evaluate independent battles concurrently.
        var starts = Enumerable.Range(0, evaluation ? 600 : 3000).Select(i =>
        {
            var count = random.Next(2, 21);
            var other = Math.Clamp(count + random.Next(-6, 7), 1, 20);
            var own = Raise(true, count);
            var enemy = Raise(false, other);
            return (i, own, enemy);
        }).ToArray();
        var rows = new string[starts.Length * 2];
        Parallel.ForEach(starts, new ParallelOptions { MaxDegreeOfParallelism = 3 }, start =>
        {
            var (i, own, enemy) = start;
            foreach (var attack in new[] { true, false })
            {
                ArmyState Side(ArmyState army, bool left) => army with
                {
                    Id = left ? AttackerId : DefenderId, Nation = left ? "rome" : "carthage", Y = left ? 43 : 44,
                };
                var a = Side(attack ? own : enemy, true);
                var d = Side(attack ? enemy : own, false);
                var opening = Opening.Value;
                var match = new Match(options.Need("split"), (ulong)seed * 10000 + (ulong)i, "a", "d", 0);
                var game = opening with
                {
                    RandomSeed = match.Seed, ActiveSeatIndex = opening.TurnOrder.ToList().IndexOf(a.Nation),
                    Armies = ValueList.From(new[] { a, d }), Fleets = ValueList<FleetState>.Empty,
                    Nations = ValueList.From(opening.Nations.Select(n => n.Id == (attack ? a : d).Nation
                        ? n with { Control = SeatControl.Human } : n)),
                };
                ITacticalGeneral player = general == "focus-v3" ? new FocusV3() : new FocusGeneral(true);
                var result = PlayTactical(match, game, attack ? player : new ComputerGeneral(),
                    attack ? new ComputerGeneral() : player, 400);
                if (result.Outcome == "watchdog") throw new TacticalAutomationLimitException(400);
                static object View(ArmyState army) => new
                {
                    army.Morale, Units = army.Units.Select(u => new { u.UnitTypeId, u.Troops, u.Quality }),
                };
                rows[2 * i + (attack ? 0 : 1)] = Json.Compact(new
                {
                    match.Seed, Attack = attack, Own = View(own), Enemy = View(enemy),
                    Won = result.Outcome == (attack ? "attacker" : "defender"),
                    Lost = attack ? result.AttackerLost : result.DefenderLost,
                    EnemyLost = attack ? result.DefenderLost : result.AttackerLost,
                });
            }
        });
        foreach (var row in rows) output.WriteLine(row);
        return 0;
    }
}
