using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Model;
using IC2.Engine.Strength;

namespace IC2.Experiments;

public static partial class TacticalArena
{
    // L light infantry, H heavy infantry, A archers, C light cavalry, K heavy cavalry.
    private sealed record Formation(string Name, string Units, int Fill, int Quality, int Morale);

    private static readonly Formation[] Formations =
    [
        new("remnant", "HLACK", 43, 7, 54),
        new("guard", "HHKHHKAH", 85, 7, 69),
        new("horse", "CCKLCAKKCAC", 70, 5, 65),
        new("bows", "AHAALAAHACAAHA", 78, 4, 62),
        new("line", "LHHACKHLHCAKHLHA", 75, 5, 68),
        new("levy", "LLHALLCLHALLALHACLHL", 48, 3, 57),
    ];

    private static ArmyState Muster(Formation formation, bool attacker, bool evaluation)
    {
        var rules = Source.Value.Ruleset;
        var units = formation.Units.Select((code, index) =>
        {
            var id = code switch
            {
                'L' => "light_infantry", 'H' => "heavy_infantry", 'A' => "archers",
                'C' => "light_cavalry", 'K' => "heavy_cavalry",
                _ => throw new ArgumentException("Unknown unit code."),
            };
            var fill = formation.Fill + ((7 * index + (evaluation ? 11 : 0)) % 21) - 10;
            var quality = formation.Quality + ((index + (evaluation ? 1 : 0)) % 3) - 1;
            return new UnitSlot(formation.Name == "horse" ? 11 : 0, id,
                rules.UnitTypeById(id)!.StandardBattalionSize * fill / 100, quality, $"Field {index + 1}");
        }).ToArray();
        // Scale proportionally, rounding down per unit so that even a full levy is legal.
        var total = units.Sum(u => u.Troops);
        var cap = rules.ArmyManagement.MaxTroopsPerArmy;
        if (total > cap)
            units = units.Select(u => u with { Troops = (int)((long)u.Troops * cap / total) }).ToArray();
        var morale = formation.Morale + (evaluation ? formation.Morale > 60 ? -5 : 6 : 0);
        return Army(attacker ? AttackerId : DefenderId, attacker ? "rome" : "carthage",
            101, attacker ? 43 : 44, ValueList.From(units)) with { Morale = morale };
    }

    internal static Dictionary<string, ArmyState> StudyArmies(bool attacker, bool evaluation) =>
        Formations.ToDictionary(f => f.Name, f => Muster(f, attacker, evaluation));

    private static SortedDictionary<string, int> TroopsByType(ArmyState? army)
    {
        var troops = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (army != null)
            foreach (var u in army.Units)
                troops[u.UnitTypeId] = troops.GetValueOrDefault(u.UnitTypeId) + u.Troops;
        return troops;
    }

    internal static int FieldStudy(Options options)
    {
        var split = options.Need("split");
        var evaluation = split switch
        {
            "development" => false, "evaluation" or "evaluation-v3" => true,
            _ => throw new ArgumentException("Choose development, evaluation or evaluation-v3."),
        };
        var name = options.Need("general");
        if (name is not ("computer" or "focus" or "focus-v2" or "focus-v3"))
            throw new ArgumentException("Choose computer, focus, focus-v2 or focus-v3.");
        var make = GeneralFactory(name);
        var opening = Opening.Value;
        var rules = Source.Value.Ruleset;
        var attackers = StudyArmies(true, evaluation);
        var defenders = StudyArmies(false, evaluation);
        var path = options.Need("out");
        if (File.Exists(path))
            throw new ArgumentException("Choose a new field-study output file.");
        using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew))
            { AutoFlush = true, NewLine = "\n" };
        var seeds = split == "evaluation-v3" ? Enumerable.Range(2209301, 15)
            : Enumerable.Range(evaluation ? 2208151 : 2208101, evaluation ? 6 : 3);
        foreach (var (a, left) in attackers)
        foreach (var (d, right) in defenders)
        foreach (var attack in new[] { true, false })
        {
            int Power(ArmyState army) => ArmyPower.Compute(army.Units, army.Morale, rules);
            var human = attack ? left : right;
            var game = opening with
            {
                ActiveSeatIndex = opening.TurnOrder.ToList().IndexOf(left.Nation),
                Armies = ValueList.From(new[] { left, right }),
                Fleets = ValueList<FleetState>.Empty,
                Nations = ValueList.From(opening.Nations.Select(n => n.Id == human.Nation ? n with { Control = SeatControl.Human } : n)),
            };
            foreach (var number in seeds)
            {
                var match = new Match(split, (ulong)number, a, d, 100 * Power(left) / Power(right));
                var result = PlayTactical(match, game with { RandomSeed = match.Seed },
                    attack ? make() : new ComputerGeneral(), attack ? new ComputerGeneral() : make(), 400, out var after);
                output.WriteLine(Json.Compact(new { General = name, Role = attack ? "attacker" : "defender",
                    AttackerMorale = left.Morale, DefenderMorale = right.Morale, Result = result,
                    Start = TroopsByType(human), Finish = TroopsByType(after?.ArmyById(human.Id)) }));
            }
        }
        return 0;
    }
}
