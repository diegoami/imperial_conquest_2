using IC2.Host.Observation;
using System.Text.Json.Nodes;

namespace IC2.Experiments;

/// <summary>
/// The sea. Stacks that have no work left on their landmass are carried to the one where they are worth most. The crossing is worked out from
/// the map: a sea tile that touches both shores carries several stacks a turn, a longer lane one stack a trip.
/// </summary>
public sealed partial class Strategist
{
    private readonly List<Route> _routes = [];
    private readonly HashSet<string> _following = new(StringComparer.Ordinal);
    private readonly HashSet<string> _boarding = new(StringComparer.Ordinal);
    private HashSet<int> _landings = [];
    private Dictionary<string, FleetRow> _fleets = [];

    private sealed class Route(int from, int to, int board, int land)
    {
        public int From { get; } = from;

        public int To { get; } = to;

        public int Board { get; } = board;

        public int Land { get; } = land;

        public string? Fleet { get; set; }

        /// <summary>The capital this crossing is for, when it carries a strike.</summary>
        public string? Target { get; init; }
    }

    private sealed record Shore(int Id, int RivalTowns, int OwnTowns, List<Stack> Stacks);

    private int Landmass(Stack army) => _map.Landmass(army.Tile);

    private void ReadFleets() => _fleets = _seat.Reads.Fleets(_seat.Token, Me).ToDictionary(fleet => fleet.Id, StringComparer.Ordinal);

    private void Ferry(Route? advance)
    {
        ReadFleets();
        PlanRoutes();
        PrepareCrossing(advance);
        _landings = _routes.Concat(_missions.Select(mission => mission.Route).OfType<Route>()).Select(route => route.Land).ToHashSet();
        foreach (var route in _routes)
        {
            Man(route);
            if (route.Fleet is not null && _fleets.TryGetValue(route.Fleet, out var fleet) && !fleet.UnderConstruction)
            {
                Provision(fleet);
                Run(route, fleet);
            }
        }
    }

    private void PlanRoutes()
    {
        foreach (var route in _routes.Where(route => route.Fleet is not null && !_fleets.ContainsKey(route.Fleet)))
        {
            route.Fleet = null; // sunk
        }

        var shores = Shores();
        var carrying = _routes.Where(route => route.Fleet is not null && _fleets.TryGetValue(route.Fleet, out var fleet) && fleet.CarriedArmyId is not null).ToHashSet();
        _routes.RemoveAll(route => !carrying.Contains(route) && (Wanted(shores, route.To) == 0
            || (!KeepsPreparation(route) && !LeavesSoon(shores, route.From) && !Mine.Any(army => _boarding.Contains(army.Id) && Landmass(army) == route.From))));
        _boarding.RemoveWhere(id => !_armies.ContainsKey(id) || _routes.All(route => route.From != Landmass(_armies[id])));
        if (Unity < settings.HoldUnity)
        {
            return;
        }

        foreach (var from in shores.Values.Where(shore => LeavesSoon(shores, shore.Id)).OrderByDescending(shore => shore.Stacks.Count).ThenBy(shore => shore.Id).ToList())
        {
            var limit = from.Stacks.Count >= 6 && Spare > 3_000 ? 3 : from.Stacks.Count >= 3 ? 2 : 1;
            while (_routes.Count(route => route.From == from.Id) < limit)
            {
                var best = shores.Values.Where(to => to.Id != from.Id && Wanted(shores, to.Id) > 0)
                    .Select(to => (To: to, Worth: Worth(to) / (1 + _routes.Count(route => route.To == to.Id)), Crossing: Crossing(from.Id, to)))
                    .Where(option => option.Crossing is not null && (_routes.All(route => route.To != option.To.Id) || option.To.RivalTowns > 20))
                    .OrderByDescending(option => option.Worth / (1 + (option.Crossing!.Value.Cost / 60.0))).ThenBy(option => option.To.Id).FirstOrDefault();
                if (best.Crossing is not { } crossing)
                {
                    break;
                }

                _routes.Add(new Route(from.Id, best.To.Id, crossing.Board, crossing.Land));
                Say($"  crossing: board at {_map.Spot(crossing.Board)}, land at {_map.Spot(crossing.Land)}, for {best.To.RivalTowns} rival towns");
            }
        }
    }

    private Dictionary<int, Shore> Shores()
    {
        var found = new Dictionary<int, Shore>();
        Shore At(int id) => found.TryGetValue(id, out var shore) ? shore : found[id] = new Shore(id, 0, 0, []);
        foreach (var town in _cities.Values)
        {
            foreach (var id in _map.Shores(Tile(town)))
            {
                found[id] = town.Owner == Me ? At(id) with { OwnTowns = At(id).OwnTowns + 1 } : At(id) with { RivalTowns = At(id).RivalTowns + 1 };
            }
        }

        foreach (var army in Mine.Where(army => army.Siege >= 12_000))
        {
            At(Landmass(army)).Stacks.Add(army);
        }

        return found;
    }

    /// <summary>The stacks of a landmass leave it when hardly anything is left to take there.</summary>
    private bool Leaves(Dictionary<int, Shore> shores, int id) => Done(shores, id)
        || (shores.TryGetValue(id, out var shore) && Restless && shore.Stacks.Count(army => _lazy.Contains(army.Id)) >= 2);

    /// <summary>A fleet takes twelve turns to build, so the crossing is prepared while the last wars on the landmass go on.</summary>
    private bool LeavesSoon(Dictionary<int, Shore> shores, int id) => Leaves(shores, id)
        || (shores.TryGetValue(id, out var shore) && shore.Stacks.Count >= 4 && Spare > 4_000 && shore.RivalTowns <= Math.Max(settings.Leftover, shore.OwnTowns / 4));

    private bool Done(Dictionary<int, Shore> shores, int id) => shores.TryGetValue(id, out var shore) && shore.Stacks.Count > 0
        && shore.RivalTowns <= Math.Max(2, Math.Min(settings.Leftover, shore.OwnTowns / 6));

    /// <summary>How many stacks this landmass still calls for.</summary>
    private int Wanted(Dictionary<int, Shore> shores, int id)
    {
        if (!shores.TryGetValue(id, out var shore) || shore.RivalTowns == 0)
        {
            return 0;
        }

        if (shore.RivalTowns < settings.SmallShore && _nations.Values.Where(nation => nation.Id != Me).Sum(nation => nation.Cities) > 40)
        {
            return 0;
        }

        var full = shore.RivalTowns > 40 ? 9 : shore.RivalTowns > 12 ? 6 : 3;
        return Math.Max(0, full - shore.Stacks.Count);
    }

    /// <summary>Towns there, and whole nations that end with a capital there.</summary>
    private double Worth(Shore shore)
    {
        var sum = 0.0;
        foreach (var town in _cities.Values.Where(town => town.Owner != Me && _map.Shores(Tile(town)).Contains(shore.Id)))
        {
            var held = _cities.Values.Where(city => city.Owner == town.Owner).ToList();
            sum += Ends(town, _nations[town.Owner].Unity, held) ? held.Count + 5 : 1;
        }

        return sum;
    }

    private (int Board, int Land, int Cost)? Crossing(int from, Shore to)
    {
        var homes = Homes.Where(home => _map.Shores(Tile(home)).Contains(from)).Select(Tile).ToList();
        if (homes.Count == 0)
        {
            return null;
        }

        var goals = _cities.Values.Where(town => town.Owner != Me && _map.Shores(Tile(town)).Contains(to.Id)).ToList();
        var capital = goals.Where(town => town.Capital).Select(Tile).ToList();
        var aims = capital.Count > 0 && to.RivalTowns <= 20 ? capital : goals.Select(Tile).ToList();
        var used = _routes.Select(route => route.Board).ToHashSet();
        // Passengers spend the landing turn exposed. Prefer an unguarded
        // approach when the detour is shorter than a week's march.
        var guards = FocusPlanning ? _armies.Values.Where(a => Hostile(a.Nation)
            && Landmass(a) == to.Id && a.Troops >= 10000).ToList() : [];
        return _map.Crossing(
            from, to.Id,
            tile => used.Contains(tile) ? Geography.Far : Math.Max(0, homes.Min(home => _map.Distance(home, tile)) - 2),
            tile => aims.Min(aim => _map.Distance(aim, tile))
                + (guards.Any(a => _map.Distance(a.Tile, tile) <= 8) ? 10 : 0), settings.Voyage);
    }

    private void Man(Route route)
    {
        if (route.Fleet is not null && _fleets.ContainsKey(route.Fleet))
        {
            return;
        }

        var minimumShips = Reinforcements && route.Target is not null ? 100 : 20;
        var taken = _routes.Concat(_missions.Select(mission => mission.Route).OfType<Route>()).Select(other => other.Fleet).ToHashSet();
        var lane = _map.LaneTo(route.Board);
        var idle = _fleets.Values.Where(fleet => !taken.Contains(fleet.Id) && fleet.Ships >= minimumShips && (fleet.UnderConstruction || !_map.IsSea(_map.At(fleet.X, fleet.Y)) || lane[_map.At(fleet.X, fleet.Y)] < Geography.Far))
            .OrderBy(fleet => fleet.UnderConstruction).ThenByDescending(fleet => fleet.Ships).FirstOrDefault();
        if (idle is not null)
        {
            route.Fleet = idle.Id;
            return;
        }

        var ships = Math.Min(100, Spare / 12);
        var port = Homes.Select(home => (Home: home, Cost: _map.Near(Tile(home)).Where(_map.IsSea).Select(tile => lane[tile]).DefaultIfEmpty(Geography.Far).Min()))
            .Where(option => option.Cost < Geography.Far).OrderBy(option => option.Cost).ThenBy(option => option.Home.Id, StringComparer.Ordinal).Take(4).ToList();
        if (ships < minimumShips)
        {
            return;
        }

        foreach (var (home, _) in port)
        {
            var name = "f" + NewName();
            if (Order("order-fleet", ("city_id", home.Id), ("ships", ships), ("new_fleet_id", name)))
            {
                route.Fleet = name;
                ReadFleets();
                Say($"  {ships} ships at {home.Id}");
                return;
            }
        }
    }

    private void Provision(FleetRow fleet)
    {
        var town = _map.Near(_map.At(fleet.X, fleet.Y)).Select(tile => _townAt.GetValueOrDefault(tile)).FirstOrDefault(town => town?.Owner == Me);
        if (town is null)
        {
            return;
        }

        var room = (fleet.Ships * 8) - fleet.SupplyTons;
        if (room > 100)
        {
            Order("buy-fleet-supply", ("fleet_id", fleet.Id), ("city_id", town.Id), ("tons", room));
        }

        if (fleet.ConditionPercent < 85 && fleet.CarriedArmyId is null)
        {
            Order("repair-fleet", ("fleet_id", fleet.Id), ("points", 100 - fleet.ConditionPercent));
        }
    }

    private void Run(Route route, FleetRow fleet)
    {
        if (fleet.CarriedArmyId is { } aboard)
        {
            if (Sail(fleet, route.Land) == route.Land)
            {
                Disembark(aboard, route);
            }

            return;
        }

        var shores = Shores();
        var wanted = Wanted(shores, route.To);
        var passengers = Passengers(route, shores).ToList();
        var march = _map.MarchTo(route.Board);
        if (!passengers.Any(army => march[army.Tile] <= 7))
        {
            Dock(fleet, route.Board); // a fleet in its own town cannot be attacked
        }

        // The first landing on a hostile shore is made by several stacks together.
        var there = shores.TryGetValue(route.To, out var beyond) ? beyond.Stacks.Count : 0;
        var ashore = passengers.Count(army => march[army.Tile] <= 8);
        var together = there >= 2 || ashore >= Math.Min(settings.Muster, passengers.Count) || !Hostilities(route.To);
        var at = passengers.Any(army => march[army.Tile] <= 7) ? Sail(fleet, route.Board) : -1;
        foreach (var army in passengers)
        {
            var follows = _following.Contains(army.Id);
            if (wanted <= 0 && !follows)
            {
                continue;
            }

            _reserved.Add(army.Id);
            if (Interrupt(army, "ferry")) return;
            _boarding.Add(army.Id);
            wanted--;
            if (Embark(army, fleet, route, together ? at : -1) && route.Board != route.Land)
            {
                return; // the fleet is under way with it
            }
        }
    }

    /// <summary>Enemy armies that could meet a landing there.</summary>
    private bool Hostilities(int landmass) => _armies.Values.Any(army => Hostile(army.Nation) && _map.Landmass(army.Tile) == landmass && army.Field >= 8_000);

    private IEnumerable<Stack> Passengers(Route route, Dictionary<int, Shore> shores)
    {
        if (!Leaves(shores, route.From) && !Mine.Any(army => _boarding.Contains(army.Id) || _following.Contains(army.Id)))
        {
            return []; // the ships are ready before the stacks are free
        }

        var march = _map.MarchTo(route.Board);
        var stacks = Mine.Where(army => Landmass(army) == route.From && !_reserved.Contains(army.Id) && !_recruiters.Contains(army.Id) && march[army.Tile] < Geography.Far
            && (army.Siege >= 12_000 || _following.Contains(army.Id)) && !Staging(army) && _missions.All(mission => mission.Stack != army.Id)).ToList();
        if (!Done(shores, route.From))
        {
            stacks.RemoveAll(army => !_lazy.Contains(army.Id) && !_following.Contains(army.Id) && !_boarding.Contains(army.Id));
        }

        var stay = shores[route.From].RivalTowns == 0 ? 0 : Done(shores, route.From) ? Math.Min(2, stacks.Count / 4) : (stacks.Count + 2) / 3;
        // Avoid evacuating the last expedition only to order a return crossing next turn.
        if (Finishing && shores[route.From].RivalTowns > 0)
            stay = Math.Max(stay, stacks.Count - Math.Max(0, shores[route.From].Stacks.Count - 2));
        return stacks.OrderBy(army => !_following.Contains(army.Id)).ThenBy(army => march[army.Tile]).ThenBy(army => army.Id, StringComparer.Ordinal)
            .Take(stacks.Count - stay).ToList();
    }

    /// <summary>What this stack could bring against a town in one ship load of 50,000 men: archers count three times, and go first.</summary>
    private int LoadSiege(Stack army)
    {
        var units = _seat.Reads.Force(_seat.Token, army.Id)!.Units;
        if (Reinforcements) return LandingStrength(units, army.Morale);
        // Keep the historical estimate for the v3 control.
        var (men, load) = (0, 0);
        foreach (var unit in units.OrderBy(unit => unit.UnitTypeId != "archers").ThenByDescending(unit => unit.Troops))
        {
            if (men + unit.Troops <= 50_000)
            {
                men += unit.Troops;
                load += unit.Troops * (unit.UnitTypeId == "archers" ? 3 : 1);
            }
        }

        return (int)((long)load * army.Morale / 8_000);
    }

    // Same whole units and order as a strike's split below. Classical siege
    // strength divides the weighted troop count by 80 before applying morale.
    public static int LandingStrength(IReadOnlyList<UnitView> units, int morale)
    {
        var remaining = 50_000;
        var strength = 0;
        foreach (var unit in units.OrderBy(u => u.UnitTypeId, StringComparer.Ordinal).ThenByDescending(u => u.Troops))
        {
            if (unit.Troops > remaining) continue;
            remaining -= unit.Troops;
            strength += unit.Troops * (unit.UnitTypeId == "archers" ? 3 : 1);
        }

        return strength / 80 * morale;
    }

    private bool Embark(Stack army, FleetRow fleet, Route route, int at)
    {
        if (army.Moves > 0 && _map.Distance(army.Tile, route.Board) > 1)
        {
            Supply(army);
            Hire(army);
            Approach(army, "board:" + army.Id, _map.MarchTo(route.Board), Reach(army));
        }

        if (at != route.Board || _map.Distance(army.Tile, route.Board) > 1)
        {
            return false;
        }

        // Approach can spend the final move. Read the actual remaining allowance
        // before splitting a passenger or trying to embark (#2251).
        if (FocusPlanning && _seat.Reads.Force(_seat.Token, army.Id) is not { Moves: > 0 })
            return false;

        var limit = fleet.Ships * 500;
        if (army.Troops > limit)
        {
            var units = _seat.Reads.Force(_seat.Token, army.Id)!.Units.Select((unit, index) => (unit.UnitTypeId, unit.Troops, Index: index))
                .OrderBy(unit => unit.UnitTypeId, StringComparer.Ordinal).ThenByDescending(unit => unit.Troops).ToList(); // archers come first
            var (load, first) = (0, new HashSet<int>());
            var strike = route.Target is not null;
            foreach (var unit in strike ? units : units.Where((_, i) => i % 2 == 0).Concat(units.Where((_, i) => i % 2 == 1)))
            {
                if (load + unit.Troops <= limit)
                {
                    load += unit.Troops;
                    first.Add(unit.Index);
                }
            }

            var name = NewName();
            var rest = Enumerable.Range(0, units.Count).Where(index => !first.Contains(index)).Select(index => (JsonNode)index).ToArray();
            if (first.Count == 0 || rest.Length == 0 || !Order("split-army", ("army_id", army.Id), ("new_army_id", name), ("unit_indexes", new JsonArray(rest))))
            {
                return false;
            }

            _following.Add(name);
            _reserved.Add(name);
            ReadArmies();
            if (FocusPlanning && _armies[army.Id].Moves <= 0)
                return false;
        }

        if (route.Board == route.Land && Landing(route) < 0)
        {
            return false;
        }

        if (!Order("embark-army", ("army_id", army.Id), ("fleet_id", fleet.Id)))
        {
            return false;
        }

        _following.Remove(army.Id);
        _boarding.Remove(army.Id);
        if (route.Board == route.Land)
        {
            Disembark(army.Id, route);
        }

        ReadArmies();
        return true;
    }

    private int Landing(Route route)
    {
        var taken = _armies.Values.Select(army => army.Tile).ToHashSet();
        List<int> goals = route.Target is { } target ? [Tile(_cities[target])]
            : _cities.Values.Where(town => town.Owner != Me && _map.Shores(Tile(town)).Contains(route.To)).Select(Tile).ToList();
        return _map.Near(route.Land).Where(tile => _map.Landmass(tile) == route.To && _map.Walkable(tile) && !taken.Contains(tile))
            .OrderBy(tile => goals.Count == 0 ? 0 : goals.Min(goal => _map.Distance(goal, tile))).ThenBy(tile => tile).FirstOrDefault(-1);
    }

    private void Disembark(string army, Route route)
    {
        var tile = Landing(route);
        if (tile < 0)
        {
            return;
        }

        var (x, y) = _map.Spot(tile);
        if (Order("disembark-army", ("army_id", army), ("x", x), ("y", y)))
        {
            Say($"  {army} landed at {(x, y)}");
            ReadArmies();
        }
    }

    /// <summary>Goes to the own town nearest to the boarding tile.</summary>
    private void Dock(FleetRow fleet, int board)
    {
        var here = _map.At(fleet.X, fleet.Y);
        if (_townAt.TryGetValue(here, out var town) && town.Owner == Me)
        {
            return;
        }

        var harbour = (_seat.Reads.Moves(_seat.Token, fleet.Id).Value?.Tiles ?? []).Select(option => _map.At(option.X, option.Y))
            .Where(tile => _townAt.TryGetValue(tile, out var port) && port.Owner == Me)
            .OrderBy(tile => _map.Distance(tile, board)).ThenBy(tile => tile).FirstOrDefault(-1);
        if (harbour < 0)
        {
            Sail(fleet, board);
            return;
        }

        var (x, y) = _map.Spot(harbour);
        Order("move-fleet", ("fleet_id", fleet.Id), ("x", x), ("y", y));
    }

    /// <summary>Sails toward the tile and says where the fleet is now.</summary>
    private int Sail(FleetRow fleet, int goal)
    {
        var here = _map.At(fleet.X, fleet.Y);
        if (here == goal)
        {
            return here;
        }

        var lane = _map.LaneTo(goal);
        var from = _map.IsSea(here) ? lane[here] : Geography.Far;
        var best = (_seat.Reads.Moves(_seat.Token, fleet.Id).Value?.Tiles ?? []).Select(option => (Left: lane[_map.At(option.X, option.Y)], option.Cost, Tile: _map.At(option.X, option.Y)))
            .OrderBy(step => step.Left).ThenBy(step => step.Cost).ThenBy(step => step.Tile).FirstOrDefault((Left: Geography.Far, Cost: 0, Tile: here));
        if (best.Left >= from)
        {
            return here;
        }

        var (x, y) = _map.Spot(best.Tile);
        return Order("move-fleet", ("fleet_id", fleet.Id), ("x", x), ("y", y)) ? best.Tile : here;
    }
}
