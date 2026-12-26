using System.Globalization;

namespace IC2.Experiments;

public sealed record StagingDecision(string Army, int Units, int From, int To, bool Danger, string[] Towns);

/// <summary>What one stack does in its turn: strike, besiege, batter, hire, rest or march on.</summary>
public sealed partial class Strategist
{
    internal Action<StagingDecision>? ObserveStaging { get; set; }

    private readonly HashSet<string> _guarded = new(StringComparer.Ordinal);

    private sealed record Target(double Score, string Name, double Turns);

    private List<string> MarchingOrder()
    {
        _guarded.Clear();
        var wall = _gather is null ? -1 : Tile(_cities[_gather]);
        bool AtWall(Stack army) => wall >= 0 && _map.Distance(army.Tile, wall) <= 12;

        // Before a wall the weakest goes first and the strongest last, because every assault wears the town down.
        return Mine.OrderBy(army => AtWall(army) ? 0 : IsTrain(army) ? 1 : 2).ThenBy(army => AtWall(army) ? army.Siege : -army.Siege)
            .ThenBy(army => army.Id, StringComparer.Ordinal).Select(army => army.Id).ToList();
    }

    private Dictionary<int, int> Reach(Stack army)
    {
        var found = new Dictionary<int, int> { [army.Tile] = 0 };
        foreach (var option in _seat.Reads.Moves(_seat.Token, army.Id).Value?.Tiles ?? [])
        {
            found[_map.At(option.X, option.Y)] = option.Cost;
        }

        return found;
    }

    /// <summary>A hostile army that can reach the tile soon and is not clearly weaker.</summary>
    private bool Threatened(int tile, Stack army) => _armies.Values.Any(other => Hostile(other.Nation)
        && _map.Distance(tile, other.Tile) <= settings.AvoidTiles && Dangerous(army, other));

    private void Go(Stack army, int tile)
    {
        if (tile != army.Tile)
        {
            var (x, y) = _map.Spot(tile);
            if (Order("move", ("army_id", army.Id), ("x", x), ("y", y)))
            {
                army.Tile = tile;
            }
        }
    }

    private void March(Stack army)
    {
        _lazy.Remove(army.Id);
        Supply(army);
        if (army.Moves <= 0)
        {
            Tally(army, "spent");
            return;
        }

        if (_turn % 3 == 0)
        {
            Consolidate(army);
        }

        Hire(army);
        var reach = Reach(army);
        if (Strike(army, reach))
        {
            Tally(army, "strike");
            return;
        }

        if (FocusPlanning && Regroup(army, reach))
        {
            Tally(army, "regroup");
            return;
        }

        if (Staging(army))
        {
            var from = army.Tile;
            var danger = Threatened(from, army);
            Tally(army, danger ? "staging, retreats" : "staging");
            if (danger) Idle(army, reach);
            ObserveStaging?.Invoke(new(army.Id, army.Units, from, army.Tile, danger, RecruitingSites(from)));
            return;
        }

        if (Batter(army, reach))
        {
            Tally(army, "batter");
            return;
        }

        var train = IsTrain(army);
        var choices = army.Siege >= 3_000 ? Targets(army) : [];
        var soon = choices.Take(3).Any(choice => choice.Turns <= 1);
        if (!(Finishing && choices.Any(c => c.Turns <= 5)) && (army.Units <= (Spare > 3_000 ? 12 : 6) || !soon) && !train && Shop(army, reach))
        {
            Tally(army, "shop");
            return;
        }

        if (!soon && Forage(army, reach))
        {
            Tally(army, "forage");
            return;
        }

        var free = choices.Where(choice => !_claimed.ContainsKey(choice.Name) || choice.Name == _gather).ToList();
        var order = free.Count > 0 ? free : choices;
        if (_goals.TryGetValue(army.Id, out var name) && choices.FirstOrDefault(choice => choice.Name == name) is { } old && !_claimed.ContainsKey(name))
        {
            order = [.. order.Where(choice => choice.Turns <= 1 || choice.Score > 2.5 * old.Score).Take(2), old, .. order];
        }

        foreach (var choice in order.Take(8))
        {
            if (Pursue(army, choice, reach))
            {
                return;
            }
        }

        _lazy.Add(army.Id);
        Tally(army, choices.Count == 0 ? "idle" : "blocked");
        Idle(army, reach);
    }

    private bool Pursue(Stack army, Target choice, Dictionary<int, int> reach)
    {
        if (choice.Name.StartsWith("army:", StringComparison.Ordinal))
        {
            return _armies.TryGetValue(choice.Name[5..], out var other) && !_claimed.ContainsKey(choice.Name)
                && Approach(army, choice.Name, _map.MarchOnceTo(other.Tile), reach);
        }

        var town = _cities[choice.Name];
        if (town.Owner == Me)
        {
            return false;
        }

        var ready = reach.Where(step => _map.Distance(step.Key, Tile(town)) == 1 && step.Value < army.Moves).OrderBy(step => step.Value).ThenBy(step => step.Key).ToList();
        var opens = Worn(town) < town.Defence && Worn(town) * 1.05 < army.Siege;
        if (ready.Count > 0 && town.Defence * 1.02 >= army.Siege && choice.Name != _gather && !opens)
        {
            Tally(army, "rest");
            _claimed[choice.Name] = 1; // in reach: rest until the morale is there
            Rest(army, reach);
            return true;
        }

        var safe = ready.Where(step => !Threatened(step.Key, army)).ToList();
        if (ready.Count > 0 && (safe.Count > 0 || (Value(town, army.Siege) >= 9 && (!Roles || Hunter(army) >= 0.5))))
        {
            _claimed[choice.Name] = 1;
            Go(army, (safe.Count > 0 ? safe : ready)[0].Key);
            Tally(army, "siege");
            Besiege(army, town);
            return true;
        }

        return Approach(army, choice.Name, _map.MarchTo(Tile(town)), reach);
    }

    private bool Besiege(Stack army, CityFact town)
    {
        if (!Order("besiege-city", ("army_id", army.Id), ("city_id", town.Id)))
        {
            return false;
        }

        ReadCities();
        ReadNations();
        ReadArmies();
        var now = _cities[town.Id];
        Say(now.Owner == Me ? $"  {army.Id} ({army.Siege}) took {town.Id} ({town.Defence}) from {town.Owner}"
            : $"  {army.Id} ({army.Siege}) assaulted {town.Id}: {town.Defence} to {now.Defence}");
        if (_armies.TryGetValue(army.Id, out var after))
        {
            Supply(after);
            Hire(after);
        }

        return true;
    }

    private bool Approach(Stack army, string goal, int[] march, Dictionary<int, int> reach)
    {
        var hungry = army.Supply * 100 < army.Troops * 45 / 100;
        var step = reach.Where(step => !Threatened(step.Key, army))
            .Select(step => (Left: march[step.Key] - (hungry && Pantry(step.Key) > 40 ? 3 : 0), Cost: step.Value, Tile: step.Key))
            .OrderBy(step => step.Left).ThenBy(step => step.Cost).ThenBy(step => step.Tile).FirstOrDefault((Left: Geography.Far, Cost: 0, Tile: -1));
        if (step.Left >= march[army.Tile] || step.Left >= Geography.Far - 3)
        {
            return false;
        }

        Tally(army, goal[..Math.Min(5, goal.Length)] is "army:" or "join:" or "board" ? goal[..4] : "approach");
        _claimed[goal] = 1;
        _goals[army.Id] = goal;
        Go(army, step.Tile);
        Supply(army);
        return true;
    }

    /// <summary>The supplies stored in own towns beside the tile.</summary>
    private int Pantry(int tile)
    {
        var tons = 0;
        foreach (var near in _map.Near(tile))
        {
            if (_townAt.TryGetValue(near, out var town) && town.Owner == Me)
            {
                tons += town.Supply;
            }
        }

        return tons;
    }

    /// <summary>A starving stack loses morale and marches less, and nobody joins it: it goes to the best stocked town in reach before it goes on.</summary>
    private bool Forage(Stack army, Dictionary<int, int> reach)
    {
        var need = (army.Troops / 100) - army.Supply;
        if (army.Supply * 100 > army.Troops * 12 / 100)
        {
            return false;
        }

        var best = reach.Where(step => !Threatened(step.Key, army)).Select(step => (Tons: Math.Min(Pantry(step.Key), need), Cost: step.Value, Tile: step.Key))
            .OrderByDescending(step => step.Tons - (step.Cost * 4)).ThenBy(step => step.Tile).FirstOrDefault();
        if (best.Tons * 5 < need)
        {
            return false;
        }

        Go(army, best.Tile);
        Supply(army);
        Hire(army);
        return true;
    }

    private void Rest(Stack army, Dictionary<int, int> reach)
    {
        var safe = reach.Where(step => !Threatened(step.Key, army)).OrderByDescending(step => Math.Min(Pantry(step.Key), army.Troops / 100)).ThenBy(step => step.Value).ThenBy(step => step.Key).ToList();
        if (safe.Count > 0)
        {
            Go(army, safe[0].Key);
        }

        Supply(army);
    }

    // Empirical attacker wins in 64 development starts per ratio (Focus, second trial).
    private static readonly (double Ratio, double Wins)[] FocusCurve = [(0.5, 0), (0.75, 6), (1, 28), (1.5, 56), (2, 64)];

    /// <summary>Linear interpolation for planning. Campaign armies vary in size and morale.</summary>
    public static double FocusOdds(double ratio)
    {
        var points = FocusCurve;
        for (var i = 1; i < points.Length; i++)
        {
            var (low, wins) = points[i - 1];
            var (high, next) = points[i];
            if (ratio <= high)
                return (wins + (next - wins) * Math.Max(0, ratio - low) / (high - low)) / 64;
        }
        return 1;
    }

    private bool CanStrike(Stack army, Stack other)
    {
        var raider = settings.RaidTurns > 6 && _raids.Any(raid => _map.Distance(raid.Tile, other.Tile) <= 9);
        if (FocusPlanning)
        {
            var odds = Forecast(army, other, true);
            var capital = CapitalDanger(other);
            var precious = Precious(army);
            var urgent = capital || raider || _turn >= 450;
            // Protect the field force while the seat has little strategic depth.
            var guard = Guard(army, capital);
            if (Roles && !capital && _turn < 450) guard = Math.Max(guard, 1-Hunter(army));
            if (!odds.CanAttack(urgent, precious, guard)) return false;
            if (capital || _turn >= 450 || _map.Distance(army.Tile, other.Tile) > 12) return true;
            // A second opponent may strike before we move again. Don't expose
            // the last effective siege force just to win a cheap field battle.
            var minimum = precious || odds.ExpectedStrength(army.Siege) < 12000 ? 0.60 : 0.35 + guard * 0.25;
            return !_armies.Values.Any(a => a != other && Hostile(a.Nation)
                && _map.Distance(a.Tile, other.Tile) <= 8
                && Forecast(army, a, false).DefenceAfterWin(odds) < minimum);
        }
        if (tactical)
            return FocusOdds((double)army.Field / Math.Max(1, other.Field)) >= (raider ? 0.5 : 0.6);
        return army.Field >= other.Field * (raider ? Math.Min(1.1, settings.AttackRatio) : settings.AttackRatio);
    }

    /// <summary>Attacks a reachable enemy when the selected battle mode favours this stack.</summary>
    private bool Strike(Stack army, Dictionary<int, int> reach)
    {
        foreach (var other in _armies.Values.Where(other => Hostile(other.Nation) && _map.Distance(army.Tile, other.Tile) <= 12
                     && CanStrike(army, other)).OrderByDescending(other => StrikeValue(army, other)).ThenBy(other => other.Id, StringComparer.Ordinal).ToList())
        {
            var steps = reach.Where(step => _map.Distance(step.Key, other.Tile) == 1 && step.Value < army.Moves).OrderBy(step => step.Value).ThenBy(step => step.Key).ToList();
            if (steps.Count == 0)
            {
                continue;
            }

            Go(army, steps[0].Key);
            if (Order("attack-army", ("army_id", army.Id), ("target_army_id", other.Id)))
            {
                ReadArmies();
                ReadCities();
                ReadNations();
                Say($"  {army.Id} (field {army.Field}) struck {other.Id} of {other.Nation} ({other.Field}): {(_armies.ContainsKey(other.Id) ? "it stands" : "destroyed")}");
                return true;
            }

            return false;
        }

        return false;
    }

    /// <summary>Waits beside the recruiting town while units are still coming.</summary>
    private bool Staging(Stack army)
    {
        if (army.Units >= settings.MarchUnits || army.Id.StartsWith("army-", StringComparison.Ordinal))
        {
            return false;
        }

        return _own.Training.Count(slot => !slot.Ready && slot.StateCode >= slot.ReadyAtStateCode - 8 && _cities.TryGetValue(slot.CityId, out var town)
            && _map.Distance(Tile(town), army.Tile) <= 2) >= Math.Min(4, settings.MarchUnits - army.Units);
    }

    private string[] RecruitingSites(int from) => _own.Training
        .Where(slot => !slot.Ready && slot.StateCode >= slot.ReadyAtStateCode - 8
            && _cities.TryGetValue(slot.CityId, out var town) && _map.Distance(Tile(town), from) <= 2)
        .Select(slot => slot.CityId).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>Everybody near a capital that must fall assaults it, sure of failing or not.</summary>
    private bool Batter(Stack army, Dictionary<int, int> reach)
    {
        if (_gather is null || _cities[_gather].Owner == Me)
        {
            return false;
        }

        var town = _cities[_gather];
        var ready = reach.Where(step => _map.Distance(step.Key, Tile(town)) == 1 && step.Value < army.Moves && !Threatened(step.Key, army))
            .OrderBy(step => step.Value).ThenBy(step => step.Key).ToList();
        if (ready.Count == 0 || army.Siege < 4_000)
        {
            return false;
        }

        Go(army, ready[0].Key);
        return Besiege(army, town);
    }

    /// <summary>A worn stack goes out of its way for mercenaries when it can be beside them soon.</summary>
    private bool Shop(Stack army, Dictionary<int, int> reach)
    {
        var flush = Spare > 5_000;
        if (army.Units > (flush ? 17 : 14) || army.Troops > settings.StackMen * 85 / 100 || Spare < 300)
        {
            return false;
        }

        var worth = new Dictionary<int, double>();
        foreach (var offer in _offers.Where(offer => offer.Troops >= 1500))
        {
            var tile = _map.At(offer.X, offer.Y);
            if (_townAt.TryGetValue(tile, out var town) && !Hostile(town.Owner))
            {
                worth[tile] = worth.GetValueOrDefault(tile) + (offer.Troops * Kinds[offer.UnitTypeId].Worth);
            }
        }

        var (best, most) = (-1, flush ? 100.0 : 200.0);
        foreach (var (tile, amount) in worth.Where(pair => !_claimed.ContainsKey(Shelf(pair.Key)) && _map.Distance(pair.Key, army.Tile) <= 34).OrderBy(pair => pair.Key))
        {
            var distance = _map.MarchTo(tile)[army.Tile];
            if (distance <= (flush || army.Units <= 9 ? 32 : 14) && amount / (4 + distance) > most)
            {
                (best, most) = (tile, amount / (4 + distance));
            }
        }

        if (best < 0)
        {
            return false;
        }

        var march = _map.MarchTo(best);
        var steps = reach.Where(step => !Threatened(step.Key, army)).OrderBy(step => march[step.Key]).ThenBy(step => step.Value).ThenBy(step => step.Key).ToList();
        if (steps.Count == 0)
        {
            return false;
        }

        _claimed[Shelf(best)] = 1;
        Go(army, steps[0].Key);
        Supply(army);
        Hire(army);
        return march[steps[0].Key] > 0 || army.Moves <= steps[0].Value;

        static string Shelf(int tile) => "shop:" + tile.ToString(CultureInfo.InvariantCulture);
    }

    private List<Target> Targets(Stack army)
    {
        var found = new List<Target>();
        var train = IsTrain(army);
        var here = army.Tile;
        var pace = Math.Max(4, 10 - Math.Min(5, army.Troops / 20_000)) * 0.8;
        var dist = _map.MarchFrom(here, 260);
        var homes = Homes.ToList();
        var ward = train ? null : Ward(army);
        var wardGoal = ward is not null && _goals.TryGetValue(ward.Id, out var goalId) && _cities.TryGetValue(goalId, out var goalTown) ? Tile(goalTown) : -1;
        int Beside(int tile) => _map.Near(tile).Min(near => dist[near]);
        double Turns(int cost) => 1 + (Math.Max(0, cost - Math.Max(0, army.Moves - 1)) / pace);
        int FromWard(int tile) => Math.Min(_map.Distance(tile, ward!.Tile), wardGoal < 0 ? 99 : _map.Distance(tile, wardGoal));

        // The main effort of this stack: the first aim it can march to.
        var main = _aims.FirstOrDefault(aim => _cities.Values.Any(city => city.Owner == aim && Beside(Tile(city)) < Geography.Far)
            && (Hostile(aim) || aim == _aims[0]));
        void Consider(CityFact town, Func<string, double> weigh)
        {
            if (town.Owner == Me || !_nations.ContainsKey(town.Owner))
            {
                return;
            }

            var tile = Tile(town);
            var mark = train && town.Capital && _trainAim.GetValueOrDefault(army.Id) == town.Owner;
            var wall = town.Id == _gather;
            if (!wall && Worn(town) * (mark ? 1.04 : settings.SiegeMargin) >= (mark ? army.Rested : army.Siege))
            {
                return;
            }

            var distance = Beside(tile);
            if (distance >= Geography.Far)
            {
                return;
            }

            var turns = Turns(distance);
            if (wall)
            {
                found.Add(new Target(200 / turns, town.Id, turns));
                return;
            }

            var weight = mark ? 100 : weigh(town.Owner) * (train ? (turns <= 1 ? 1 : 0.01) : 1);
            if (weight <= 0)
            {
                return;
            }

            if (ward is not null)
            {
                weight *= FromWard(tile) <= 6 ? 1.5 : 0.15;
            }

            if (!train && main is not null && town.Owner != main && army.Field >= 20_000)
            {
                weight *= turns > 1 ? 0.06 : 0.3;
            }

            if (!mark)
            {
                // One connected front: near targets, beside what is already ours.
                weight *= (homes.Count(home => _map.Distance(Tile(home), tile) <= 7) >= 2 ? 1.0 : 0.35) / Math.Pow(turns, 0.7);
            }

            found.Add(new Target(weight * Value(town, army.Siege) / turns, town.Id, turns));
        }

        foreach (var town in _cities.Values)
        {
            Consider(town, Weight);
        }

        if (!train && army.Siege >= 30_000 && MayOpenWar(homes.Count) && !found.Any(target => target.Turns <= 7))
        {
            // Our enemies are far away. The next war is with whoever is near, and all stacks that are free join in the same one.
            _opening ??= _cities.Values.Where(town => town.Owner != Me && _nations.ContainsKey(town.Owner) && !Hostile(town.Owner) && town.Defence * settings.SiegeMargin < army.Siege)
                .Select(town => (town.Owner, Cost: Beside(Tile(town)))).Where(entry => entry.Cost < 60)
                .OrderBy(entry => entry.Cost + (_aims.IndexOf(entry.Owner) * 4)).ThenBy(entry => entry.Owner, StringComparer.Ordinal).Select(entry => entry.Owner).FirstOrDefault();
            foreach (var town in _cities.Values.Where(town => town.Owner == _opening))
            {
                Consider(town, _ => 1);
            }
        }

        if (Unity < HoldUnity)
        {
            // Below 650 every enemy siege turns our own towns against us: hold what is ours and take back what lies among it.
            found = found.Select(target => target.Score < 50 && homes.Count(home => _map.Distance(Tile(home), Tile(_cities[target.Name])) <= 7) < 3
                ? target with { Score = target.Score * 0.1 } : target).ToList();
        }

        foreach (var other in _armies.Values.Where(other => Hostile(other.Nation)))
        {
            // It took a town near here in the last turns, and will take the next: each costs 15 unity, where a conquest brings 9.
            var raider = settings.RaidTurns > 6 && _raids.Any(raid => _map.Distance(raid.Tile, other.Tile) <= 9);
            if (!CanStrike(army, other))
            {
                continue;
            }

            // An enemy army loose among our towns costs one or two of them a turn.
            var near = homes.Count(home => _map.Distance(Tile(home), other.Tile) <= 8);
            var wards = ward is not null && FromWard(other.Tile) <= 12;
            var hunted = other.Nation == main || _aims.Take(2).Contains(other.Nation);
            if (Roles && Hunter(army) > 0.5 && Beside(other.Tile) < Geography.Far && Turns(Beside(other.Tile)) <= 4)
            {
                var intercept = Turns(Beside(other.Tile));
                found.Add(new Target(HuntScore(army, other, intercept), "army:" + other.Id, intercept));
            }
            if (near == 0 && !wards && !hunted)
            {
                continue;
            }

            var distance = Beside(other.Tile);
            var turns = distance >= Geography.Far ? 99 : Turns(distance);
            if (FocusPlanning && CapitalDanger(other) && turns <= 6)
            {
                found.Add(new Target(80 / turns, "army:" + other.Id, turns));
            }
            else if (raider && near > 0 && turns <= settings.RaidTurns)
            {
                found.Add(new Target(40 / turns, "army:" + other.Id, turns));
            }
            else if (turns <= 6)
            {
                found.Add(new Target(5 * Math.Max(wards ? 12 : Math.Min(near, 4), hunted ? 2.5 : 0) / turns, "army:" + other.Id, turns));
            }
        }

        return [.. found.OrderByDescending(target => target.Score).ThenBy(target => target.Name, StringComparer.Ordinal)];
    }

    /// <summary>The siege train this stack guards, if one is near and unguarded.</summary>
    private Stack? Ward(Stack army)
    {
        if (army.Field < 20_000)
        {
            return null;
        }

        var ward = Mine.Where(other => IsTrain(other) && !_guarded.Contains(other.Id) && _map.Distance(other.Tile, army.Tile) <= 40)
            .OrderBy(other => _map.Distance(other.Tile, army.Tile)).ThenBy(other => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (ward is not null)
        {
            _guarded.Add(ward.Id);
        }

        return ward;
    }

    /// <summary>
    /// No tile in reach is out of danger. Maximize distance from dangerous enemies and prefer nearby supply.
    /// </summary>
    private void Flee(Stack army, Dictionary<int, int> reach)
    {
        var stronger = _armies.Values.Where(other => Hostile(other.Nation) && _map.Distance(other.Tile, army.Tile) <= 24 && Dangerous(army, other))
            .Select(other => other.Tile).ToList();
        if (stronger.Count == 0)
        {
            return;
        }

        var best = reach.OrderByDescending(step => (stronger.Min(tile => _map.Distance(tile, step.Key)) * 10) + stronger.Average(tile => _map.Distance(tile, step.Key)) + (Pantry(step.Key) > 0 ? 3 : 0))
            .ThenBy(step => step.Value).ThenBy(step => step.Key).First();
        Go(army, best.Key);
        Supply(army);
    }

    /// <summary>Nothing to take: stay clear of danger, leave a landing free, or join the nearest stack.</summary>
    private void Idle(Stack army, Dictionary<int, int> reach)
    {
        if (Threatened(army.Tile, army))
        {
            var safe = reach.Where(step => !Threatened(step.Key, army)).OrderBy(step => step.Value).ThenBy(step => step.Key).ToList();
            if (safe.Count > 0)
            {
                Go(army, safe[0].Key);
                return;
            }

            if (settings.Flee)
            {
                Flee(army, reach);
                return;
            }
        }

        var mate = Mine.Where(other => other != army && other.Units + army.Units <= 20 && other.Troops + army.Troops <= settings.StackMen)
            .OrderBy(other => _map.Distance(other.Tile, army.Tile)).ThenBy(other => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (mate is not null && army.Units < settings.MarchUnits)
        {
            Approach(army, "join:" + mate.Id, _map.MarchOnceTo(mate.Tile), reach);
            return;
        }

        if (_landings.Any(landing => _map.Distance(landing, army.Tile) == 1))
        {
            var away = reach.Where(step => _landings.All(landing => _map.Distance(landing, step.Key) > 1) && !Threatened(step.Key, army))
                .OrderBy(step => step.Value).ThenBy(step => step.Key).ToList();
            if (away.Count > 0)
            {
                Go(army, away[0].Key);
            }
        }
    }
}
