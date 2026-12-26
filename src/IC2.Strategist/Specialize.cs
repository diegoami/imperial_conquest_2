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
        foreach (var (_, a, b, steps) in plans.OrderBy(p=>p.Field.Moves + p.Train.Moves > 0).ThenByDescending(p=>p.Score))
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
        Detach(used);
    }

    // Sending a few units can specialize the two armies even without a reciprocal swap.
    // Prefer a spent recipient. Keep both forces useful and keep the moved unit out of enemy reach.
    private void Detach(HashSet<string> used)
    {
        var stacks = Mine.Where(a => !used.Contains(a.Id) && !_reserved.Contains(a.Id) && !_recruiters.Contains(a.Id)
            && !_armies.Values.Any(b => Hostile(b.Nation) && _map.Distance(a.Tile,b.Tile) <= settings.AvoidTiles + 1))
            .OrderBy(a=>a.Moves > 0).ThenBy(a=>a.Id,StringComparer.Ordinal).ToList();
        foreach (var target in stacks.Where(a=>a.Units is >= 6 and < 20))
        {
            if (used.Contains(target.Id)) continue;
            foreach (var donor in stacks.Where(a => !used.Contains(a.Id) && a.Units >= 9 && a.Units + target.Units > 20
                && _map.Distance(a.Tile,target.Tile) is 1 or 2).OrderBy(a=>_map.Distance(a.Tile,target.Tile)))
            {
                var field = Hunter(target);
                var direction = field - Hunter(donor);
                if (Math.Abs(direction) < 0.3) continue;
                var fieldTarget = direction > 0;
                var send = Roster(donor).Units.Select((u,i)=>(u,i))
                    .Where(x => fieldTarget ? Fighting(x.u) >= 0.7 && Breach(x.u) <= 6500 : x.u.UnitTypeId == "archers")
                    .OrderByDescending(x=>fieldTarget ? Fighting(x.u) : Breach(x.u)).ToArray();
                var indexes = new JsonArray();
                int men = target.Troops;
                foreach (var (u,i) in send)
                {
                    if (target.Units + indexes.Count >= 20 || donor.Units - indexes.Count <= 8 || indexes.Count == 3) break;
                    if (men + u.Troops > 100000) continue;
                    indexes.Add(i);
                    men += u.Troops;
                }
                if (indexes.Count == 0) continue;
                var across = _map.Distance(donor.Tile,target.Tile) == 2;
                if (across)
                {
                    var occupied = _armies.Values.Select(a=>a.Tile).ToHashSet();
                    foreach (var f in _seat.Reads.Fleets(_seat.Token,null)) occupied.Add(_map.At(f.X,f.Y));
                    var tile = _map.Near(donor.Tile).Where(t=>_map.Walkable(t) && !occupied.Contains(t))
                        .OrderByDescending(t=>t % _map.Width).ThenByDescending(t=>t).FirstOrDefault(-1);
                    if (tile < 0 || _map.Distance(tile,target.Tile) != 1) continue;
                    var id = NewName();
                    if (!Order("split-army", ("army_id", donor.Id), ("new_army_id", id), ("unit_indexes", indexes))) continue;
                    ReadArmies();
                    if (_map.Distance(_armies[id].Tile, target.Tile) != 1 ||
                        !Order("join-armies", ("army_id",target.Id),("absorbed_army_id",id)))
                    {
                        Order("join-armies", ("army_id",donor.Id),("absorbed_army_id",id));
                        ReadArmies();
                        used.Add(donor.Id);
                        continue;
                    }
                }
                else if (!Order("army-transfer", ("army_id",donor.Id),("partner_army_id",target.Id),("units",indexes))) continue;
                ReadArmies();
                Say($"  turn {_turn} detach {donor.Id} to {target.Id} for {(fieldTarget ? "field" : "siege")}, split {across}, recipient moves {target.Moves}, joined {_armies[target.Id].Units-target.Units}");
                used.Add(target.Id);
                used.Add(donor.Id);
                break;
            }
        }
    }
}
