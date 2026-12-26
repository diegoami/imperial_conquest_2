using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Host.Observation;

namespace IC2.Experiments;

public sealed partial class Strategist
{
    private bool Specialists => Trial is "specialists" or "combined";

    // Full unit marginal wins normalized to heavy infantry. Scale worn units for men and visible quality.
    private static double Fighting(UnitView u) => Added[u.UnitTypeId] / 125.0 *
        u.Troops / Kinds[u.UnitTypeId].Size * (0.75 + 0.05 * u.Quality);
    private static int Breach(UnitView u) => u.Troops * (u.UnitTypeId == "archers" ? 3 : 1);

    // Every swap must increase both the field army's fighting value and the other army's siege value.
    // The engine admits each arrow separately, so check the intermediate stack as well as both final ones.
    private static (double Gain, string[] Steps) Exchanges(IReadOnlyList<UnitView> field, IReadOnlyList<UnitView> train)
    {
        int f = field.Sum(u => u.Troops), s = train.Sum(u => u.Troops);
        var steps = new List<string>();
        var sent = new bool[field.Count];
        var received = new bool[train.Count];
        var gain = 0.0;
        while (true)
        {
            var best = (Score: 0.0, A: -1, B: -1, First: false);
            for (var i = 0; i < field.Count; i++)
            for (var j = 0; j < train.Count; j++)
            {
                if (sent[i] || received[j]) continue;
                var a = field[i];
                var b = train[j];
                var delta = b.Troops - a.Troops;
                if (f + delta > 100000 || s - delta > 100000) continue;
                var first = train.Count < 20 && s + a.Troops <= 100000;
                if (!first && (field.Count >= 20 || f + b.Troops > 100000)) continue;
                var fight = Fighting(b) - Fighting(a);
                var siege = Breach(a) - Breach(b);
                if (fight <= 0 || siege <= 0) continue;
                var score = fight + siege / 10500.0;
                if (score > best.Score) best = (score, i, j, first);
            }
            if (best.A < 0) break;
            sent[best.A] = received[best.B] = true;
            var outbound = $"a{best.A}:b";
            var inbound = $"b{best.B}:a";
            steps.Add(best.First ? outbound : inbound);
            steps.Add(best.First ? inbound : outbound);
            f += train[best.B].Troops - field[best.A].Troops;
            s = field.Sum(u => u.Troops) + train.Sum(u => u.Troops) - f;
            gain += best.Score;
        }
        return (gain, steps.ToArray());
    }

    private void Specialize()
    {
        // Receive units only after movement. Keep recruiters and active missions intact.
        var candidates = Mine.Where(a => a.Units >= 4 && !_reserved.Contains(a.Id) && !_recruiters.Contains(a.Id)
            && !_armies.Values.Any(b => Hostile(b.Nation) && _map.Distance(a.Tile,b.Tile) <= settings.AvoidTiles))
            .OrderBy(a=>a.Id,StringComparer.Ordinal).ToList();
        var plans = new List<(double Score, Stack Field, Stack Train, string[] Steps)>();
        foreach (var a in candidates)
        foreach (var b in candidates)
        {
            if (_map.Distance(a.Tile, b.Tile) != 1 || Hunter(a) < Hunter(b)) continue;
            var plan = Exchanges(Roster(a).Units, Roster(b).Units);
            if (plan.Steps.Length != 0) plans.Add((plan.Gain, a, b, plan.Steps));
        }
        var used = new HashSet<string>();
        foreach (var (_, a, b, steps) in plans.OrderByDescending(p=>p.Score))
        {
            if (used.Contains(a.Id) || used.Contains(b.Id)) continue;
            var field = Roster(a).Units;
            var train = Roster(b).Units;
            if (!Order("army-transfer", ("army_id", a.Id), ("partner_army_id", b.Id),
                    ("unit_steps", new JsonArray(steps.Select(s => (JsonNode)s).ToArray())))) continue;
            used.Add(a.Id);
            used.Add(b.Id);
            ReadArmies();
            var afterField = Roster(_armies[a.Id]).Units;
            var afterTrain = Roster(_armies[b.Id]).Units;
            Say($"  turn {_turn} exchange {a.Id} covers {b.Id}: field {field.Sum(Fighting):F2} to {afterField.Sum(Fighting):F2}, siege {train.Sum(Breach)} to {afterTrain.Sum(Breach)}");
            if (Trace != null)
                Say("EXCHANGE " + JsonSerializer.Serialize(new {turn=_turn,fieldId=a.Id,trainId=b.Id,field,train,afterField,afterTrain,steps}));
        }
    }
}
