using IC2.Host.Observation;

namespace IC2.Experiments;

// Research build only. No campaign or player setting.
public sealed partial class Strategist
{
    internal string Trial { get; set; } = "baseline";
    internal Func<int>? Mobilized { get; set; }
    private bool Roles => Specialists || Trial is "roles" or "both";
    private double _budget, _expansion, _battle;
    private double Credit => settings.Credit - 0.25 * _budget;
    private int HoldUnity => settings.HoldUnity + (int)Math.Round(50 * _expansion);
    private static double Unit(double x) => Math.Clamp(x, 0, 1);

    private void Judge()
    {
        if (Trial is "one" or "zero")
        {
            _budget = _expansion = _battle = Trial == "one" ? 1 : 0;
            return;
        }
        if (Trial is not ("caution" or "both" or "combined")) return;
        var homes = Homes.Select(Tile).ToArray();
        var near = _armies.Values.Where(a => Hostile(a.Nation)).Sum(a =>
            a.Field * Unit((24 - homes.Select(t => _map.Distance(t, a.Tile)).DefaultIfEmpty(24).Min()) / 16.0));
        var own = Mine.Sum(a => (double)a.Field);
        var risk = Unit(near / Math.Max(1, own) - 0.25);
        var thin = Unit((48 - homes.Length) / 40.0);
        var loss = Unit(_raids.Count / Math.Max(2, homes.Length * 0.1));
        var time = Unit((460 - _turn) / 80.0) * Unit((_cities.Count - homes.Length) / 36.0);
        var bills = Unit(-Net * 2.0 / Math.Max(1, _debtLimit + _money));
        double Smooth(double old, double value) => time * (_turn == 0 ? value : 0.35 * old + 0.65 * value);
        _budget = Smooth(_budget, Unit(0.65*bills + thin*(0.2 + 0.15*loss)) * (1 - 0.5*risk));
        _expansion = Smooth(_expansion, Unit(0.5*loss + 0.35*risk + 0.15*thin));
        _battle = Smooth(_battle, Unit(0.55*thin + 0.25*risk + 0.2*loss));
        Say($"  turn {_turn} caution money {_budget:F2}, expansion {_expansion:F2}, field {_battle:F2} because small {thin:F2}, enemy pressure {risk:F2}, losses {loss:F2}, bills {bills:F2}, time and cities left {time:F2}");
    }

    private double Guard(Stack army, bool capital)
    {
        if (capital || _turn >= 450) return 0;
        if (Trial is "caution" or "both" or "combined")
        {
            var backup = Mine.Where(a => a != army && _map.Distance(army.Tile,a.Tile) <= 12).Sum(a => a.Field);
            return _battle / (1 + backup / Math.Max(1.0, army.Field));
        }
        return _own.Nation.Cities < 40 && (Preservation != ArmyPreservation.Standard || Trial == "one") ? 1 : 0;
    }

    // Field role 1 protects the front. Siege role 0 avoids attrition.
    private double Hunter(Stack a) => Unit((4.8 - a.Siege / Math.Max(1.0,a.Field)) / 3.6);

    private double HuntScore(Stack a, Stack enemy, double turns)
    {
        var threatens = Mine.Any(u => Hunter(u) < 0.3 && _map.Distance(u.Tile,enemy.Tile) <= 11);
        var odds = Forecast(a, enemy, true);
        return (threatens ? 68 : 24) * Hunter(a) * odds.Win * odds.OwnRetained / turns;
    }

    // Added wins over an identical five-unit core in 576 paired map battles per type.
    private static readonly Dictionary<string,int> Added = new()
    {
        ["heavy_infantry"]=125, ["archers"]=24, ["light_infantry"]=54,
        ["light_cavalry"]=76, ["heavy_cavalry"]=54,
    };

    private string? Needed(CityFact town, int available, int ahead)
    {
        var place = Tile(town);
        var here = Mine.Where(a => _map.Distance(a.Tile,place) <= 2 && a.Units < 20).OrderBy(a=>a.Id,StringComparer.Ordinal).FirstOrDefault();
        var units = here is null ? new List<string>() : Roster(here).Units.Select(u=>u.UnitTypeId).ToList();
        var men = here?.Troops ?? 0;
        foreach (var slot in _seat.Reads.Nation(_seat.Token,Me)!.Training.Where(s=>s.CityId==town.Id))
        {
            if (units.Count == 20 || men + slot.Troops > 100000) { units.Clear(); men = 0; }
            units.Add(slot.UnitTypeId);
            men += slot.Troops;
        }
        if (units.Count == 20 || men > 97500) { units.Clear(); men = 0; }
        var enemies = _armies.Values.Where(a=>Hostile(a.Nation)).ToArray();
        var pressure = enemies.Sum(a=>a.Field * Unit((28 - _map.Distance(place,a.Tile))/18.0));
        var largest = enemies.Select(a=>a.Field).DefaultIfEmpty(0).Max();
        var cover = Mine.Where(a=>_map.Distance(place,a.Tile) <= 16).Sum(a=>a.Field);
        var margin = Unit((largest - Mine.Select(a=>a.Field).DefaultIfEmpty(0).Max()) / 24000.0);
        var walls = _cities.Values.Where(t=>Hostile(t.Owner)).OrderBy(t=>_map.Distance(Tile(t),place))
            .Take(8).Select(t=>(double)t.Defence).DefaultIfEmpty(0).Average();
        var siege = Unit(walls / 50000);
        var stock = units.Sum(u=>Added.GetValueOrDefault(u)) / 125.0;
        var target = 3 + 5*margin + 6*Unit((pressure-cover)/30000) + 2*(1-siege);
        var field = Unit(0.5 + (target-stock)/3 + 0.2*Unit(pressure/20000));
        if (Specialists)
        {
            // Complete a coherent formation. A safe depot with a screen can concentrate on walls.
            var screens = Mine.Where(a=>a!=here && Hunter(a)>0.6 && _map.Distance(place,a.Tile)<=30).Sum(a=>a.Field);
            var danger = Unit((pressure + 0.5*largest - screens) / 24000);
            var depth = Unit(screens / 32000.0);
            var resources = Unit((_debtLimit - 2000) / 14000.0);
            var mission = Unit(0.43 + 0.55*danger + 0.22*margin - 0.46*depth - 0.22*siege + 0.24*resources);
            var committed = Unit(units.Count / 6.0);
            var role = Unit((stock / Math.Max(1,units.Count) - 0.3) / 0.5);
            field = Unit(0.5 + 2.5*(mission-0.5) + 1.1*committed*(role-0.5));
            if (pressure > screens + 16000) field = Math.Max(field,0.85);
        }
        var cash = Unit(available/4000.0);
        var mobilized = Mobilized!();
        if (mobilized >= 100) return null;
        var tight = Unit((mobilized-65)/35.0);
        var best = double.NegativeInfinity;
        string? kind = null;
        foreach (var (id, value) in Kinds)
        {
            var cost = value.Size/200 * value.Price;
            var upkeep = value.Size/200 * value.Pay;
            if (men + value.Size > 100000 || available < cost + ahead * upkeep) continue;
            var room = Math.Min(1, (100000 - men) / (double)((20-units.Count)*value.Size));
            var breach = value.Size * (id=="archers" ? 3 : 1) / 10500.0;
            var power = field*Added[id]/125 + (1-field)*breach;
            var score = power * (0.25 + 0.75*room) * (1 + 0.25*tight*(1-value.Size/15000.0))
                - (cost + 2*upkeep)/800.0 * (0.05 + 0.55*(1-cash));
            if (score > best) (best,kind) = (score,id);
        }
        Say($"  turn {_turn} recruit {kind ?? "save"} at {town.Id} because field need {field:F2}, nearby enemy {pressure:F0}, cover {cover}, mismatch {margin:F2}, walls {walls:F0}, field equivalents {stock:F1}/{target:F1}, {units.Count} slots, {men} men, {available} available, mobilized {mobilized}%");
        return kind;
    }
}
