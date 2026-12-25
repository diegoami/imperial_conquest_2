namespace IC2.Experiments;

/// <summary>
/// Strikes. When an enemy's unity is low, or its towns are few, its whole nation falls with its capital: twenty towns or eighty for one
/// siege. So one stack that can take that capital alone drops everything else and goes, on foot or in a ship of its own.
/// </summary>
public sealed partial class Strategist
{
    private readonly List<Mission> _missions = [];

    private sealed class Mission(string target, string owner, string stack, Route? route, int turn)
    {
        public string Target { get; } = target;

        public string Owner { get; } = owner;

        public string Stack { get; } = stack;

        /// <summary>The crossing, until the stack has landed.</summary>
        public Route? Route { get; set; } = route;

        public int Begun { get; } = turn;
    }

    private void Strikes()
    {
        ReadFleets();
        _missions.RemoveAll(mission => !Stands(mission));
        if (settings.Strikes <= 0)
        {
            return;
        }

        if (_turn % 2 == 0 && Unity >= 600)
        {
            foreach (var prize in Prizes().Where(prize => _missions.All(mission => mission.Owner != prize.Owner)).Take(4))
            {
                if (_missions.Count >= settings.Strikes)
                {
                    break;
                }

                if (PlanStrike(prize) is { } mission)
                {
                    _missions.Add(mission);
                    Say($"  strike: {mission.Stack} goes for {prize.Id} ({prize.Defence}) of {prize.Owner}, unity {_nations[prize.Owner].Unity}, {_nations[prize.Owner].Cities} towns, "
                        + (mission.Route is { } route ? $"by sea from {_map.Spot(route.Board)} to {_map.Spot(route.Land)}" : "on foot"));
                }
            }
        }

        foreach (var mission in _missions.ToList())
        {
            Follow(mission);
        }
    }

    private bool Stands(Mission mission)
    {
        var aboard = mission.Route?.Fleet is { } id && _fleets.TryGetValue(id, out var fleet) && fleet.CarriedArmyId == mission.Stack;
        if (aboard)
        {
            return true;
        }

        var target = _cities[mission.Target];
        var held = _cities.Values.Where(city => city.Owner == mission.Owner).ToList();
        return _armies.TryGetValue(mission.Stack, out var army) && army.Nation == Me && _turn - mission.Begun < 45 && target.Owner == mission.Owner && target.Capital
            && Hostile(mission.Owner) && Ends(target, _nations[mission.Owner].Unity, held) && army.Rested >= 0.9 * Worn(target);
    }

    /// <summary>The stack that is there soonest, of those that are strong enough alone.</summary>
    private Mission? PlanStrike(CityFact prize)
    {
        var goal = Tile(prize);
        var need = 1.08 * Worn(prize);
        var walk = _map.MarchTo(goal);
        Mission? best = null;
        var soonest = 26.0;
        foreach (var army in Mine.Where(army => !_recruiters.Contains(army.Id) && _missions.All(mission => mission.Stack != army.Id) && army.Rested >= need)
                     .OrderByDescending(army => army.Siege).ThenBy(army => army.Id, StringComparer.Ordinal).Take(6).ToList())
        {
            var turns = walk[army.Tile] / 6.0;
            if (walk[army.Tile] < Geography.Far && turns < soonest)
            {
                (soonest, best) = (turns, new Mission(prize.Id, prize.Owner, army.Id, null, _turn));
            }

            // Building a dedicated fleet drew armies away from active fronts.
            // Reserve sea strikes for the last rivals, when a crossing can end the campaign.
            if (soonest <= 6 || (Reinforcements && !Finishing) || LoadSiege(army) < need)
            {
                continue;
            }

            var march = _map.MarchFrom(army.Tile, 90);
            var from = Landmass(army);
            foreach (var to in _map.Shores(goal))
            {
                // Cheap to board near the stack, dear to land far from the goal.
                var crossing = _map.Crossing(
                    from, to,
                    tile => _map.Near(tile).Select(near => march[near]).Min() is var way && way < Geography.Far ? way * 4 : Geography.Far,
                    tile => _map.Distance(tile, goal) <= 6 ? _map.Distance(tile, goal) * 8 : Geography.Far, 0);
                if (crossing is not { } sea || sea.Board == sea.Land)
                {
                    continue;
                }

                var way = _map.Near(sea.Board).Select(near => march[near]).Min();
                var ready = _fleets.Values.Any(fleet => !fleet.UnderConstruction && fleet.Ships >= (Reinforcements ? 100 : 90) && fleet.CarriedArmyId is null);
                if (Reinforcements && !ready && Spare < 1_200) continue;
                turns = Math.Max(way / 6.0, ready ? 3 : 13) + 3 + (_map.LaneTo(sea.Land)[sea.Board] / 20.0);
                if (turns < soonest)
                {
                    (soonest, best) = (turns, new Mission(prize.Id, prize.Owner, army.Id, new Route(from, to, sea.Board, sea.Land) { Target = prize.Id }, _turn));
                }
            }
        }

        return best;
    }

    private void Follow(Mission mission)
    {
        if (mission.Route is { } route)
        {
            Cross(mission, route);
            return;
        }

        if (!_armies.TryGetValue(mission.Stack, out var army))
        {
            return;
        }

        _reserved.Add(army.Id);
        Supply(army);
        Hire(army);
        if (army.Moves <= 0)
        {
            return;
        }

        var town = _cities[mission.Target];
        var goal = Tile(town);
        var reach = Reach(army);
        var ready = reach.Where(step => _map.Distance(step.Key, goal) == 1 && step.Value < army.Moves).OrderBy(step => Threatened(step.Key, army)).ThenBy(step => step.Value).ThenBy(step => step.Key).ToList();
        if (ready.Count > 0 && army.Siege >= Worn(town) * 1.02)
        {
            Tally(army, "siege");
            Go(army, ready[0].Key);
            Besiege(army, town);
            return;
        }

        if (ready.Count > 0)
        {
            Tally(army, "rest");
            Rest(army, reach); // before the walls, but not rested yet
            return;
        }

        if (!Approach(army, mission.Target, _map.MarchTo(goal), reach) && Threatened(army.Tile, army))
        {
            Flee(army, reach);
        }
    }

    private void Cross(Mission mission, Route route)
    {
        Man(route);
        var fleet = route.Fleet is { } id && _fleets.TryGetValue(id, out var found) ? found : null;
        if (fleet?.CarriedArmyId == mission.Stack)
        {
            if (Sail(fleet, route.Land) == route.Land)
            {
                Disembark(mission.Stack, route);
                if (_armies.ContainsKey(mission.Stack))
                {
                    mission.Route = null;
                }
            }

            return;
        }

        if (!_armies.TryGetValue(mission.Stack, out var army))
        {
            return;
        }

        // Don't immobilize the strike force in enemy reach waiting for its fleet.
        if (Reinforcements && (fleet is null || Threatened(army.Tile, army))) return;
        _reserved.Add(army.Id);
        var at = -1;
        if (fleet is { UnderConstruction: false, CarriedArmyId: null })
        {
            Provision(fleet);
            if (_map.MarchTo(route.Board)[army.Tile] <= 7)
            {
                at = Sail(fleet, route.Board);
            }
            else
            {
                Dock(fleet, route.Board);
            }
        }

        Tally(army, "board");
        if (fleet is not null)
        {
            var followers = _following.ToHashSet(StringComparer.Ordinal);
            Embark(army, fleet, route, at);
            _following.IntersectWith(followers); // what stays ashore goes back to its work
        }
    }
}
