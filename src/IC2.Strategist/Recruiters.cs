using IC2.Host.Observation;
using System.Text.Json.Nodes;

namespace IC2.Experiments;

/// <summary>
/// Mercenaries. Mobilization soon stops a nation from recruiting, but tens of thousands of mercenaries wait in the towns of the world at any
/// time. They count toward nothing but the quarter's pay, and they join any army beside their town that has some supplies and a purse. A
/// whole stack is slow and hungry; one battalion is neither. It goes round alone, and comes back as a stack.
/// </summary>
public sealed partial class Strategist
{
    private readonly HashSet<string> _recruiters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _rounds = new(StringComparer.Ordinal); // where each recruiter is going

    private void Recruiters()
    {
        _recruiters.RemoveWhere(id => !_armies.ContainsKey(id));
        if (settings.Recruiters <= 0)
        {
            return;
        }

        SendRecruiter();
        foreach (var id in _recruiters.Order(StringComparer.Ordinal).ToList())
        {
            if (_armies.TryGetValue(id, out var army))
            {
                if (!Interrupt(army, "hire")) GoRound(army);
            }
        }
    }

    /// <summary>What the pay of one more full stack would be, a quarter.</summary>
    private const int StackPay = 400;

    /// <summary>Whether the income, or the money at hand for some quarters, carries another stack.</summary>
    private bool CanPayStack()
    {
        var net = Net - (_recruiters.Count * StackPay / 2);
        return net > StackPay / 2 || _money - _floor > settings.PayQuarters * (StackPay - net);
    }

    private void SendRecruiter()
    {
        if (_recruiters.Count >= settings.Recruiters || !CanPayStack() || Spare < 300 || BestOffers(1).Count == 0)
        {
            return;
        }

        foreach (var army in Mine.Where(army => !_recruiters.Contains(army.Id) && _missions.All(mission => mission.Stack != army.Id) && army.Units >= 5 && Pantry(army.Tile) > 0 && !Threatened(army.Tile, army))
                     .OrderBy(army => _map.Distance(army.Tile, BestOffers(1)[0].Tile)).ThenBy(army => army.Id, StringComparer.Ordinal).ToList())
        {
            // The smallest battalion of archers or light infantry goes; the stack hardly misses it.
            var unit = _seat.Reads.Force(_seat.Token, army.Id)!.Units.Select((unit, index) => (Unit: unit, Index: index)).Where(entry => !entry.Unit.Mercenary)
                .OrderBy(entry => entry.Unit.UnitTypeId is not ("archers" or "light_infantry")).ThenBy(entry => entry.Unit.Troops).ThenBy(entry => entry.Index)
                .FirstOrDefault();
            if (unit.Unit is null || unit.Unit.Troops < 500)
            {
                continue;
            }

            var name = NewName();
            if (Order("split-army", ("army_id", army.Id), ("new_army_id", name), ("unit_indexes", new JsonArray(unit.Index))))
            {
                _recruiters.Add(name);
                ReadArmies();
                Say($"  recruiter {name} leaves {army.Id} with {unit.Unit.Troops} {unit.Unit.UnitTypeId}");
                return;
            }
        }
    }

    /// <summary>Towns with mercenaries on offer that we are not at war with, the most men first.</summary>
    private List<(int Tile, double Worth)> BestOffers(int count) => [.. _offers.Where(offer => offer.Troops >= 1_200 && (settings.LightMercs || offer.UnitTypeId != "light_infantry"))
        .GroupBy(offer => _map.At(offer.X, offer.Y)).Where(group => _townAt.TryGetValue(group.Key, out var town) && !Hostile(town.Owner))
        .Select(group => (Tile: group.Key, Worth: group.Sum(offer => offer.Troops * Kinds[offer.UnitTypeId].Worth)))
        .OrderByDescending(entry => entry.Worth).ThenBy(entry => entry.Tile).Take(count)];

    /// <summary>Goes beside a town in reach that can fill it up: its own, or a neutral one that sells.</summary>
    private bool Refuel(Stack army, Dictionary<int, int> reach)
    {
        var need = (army.Troops / 100) - army.Supply;
        var best = reach.Where(step => !Threatened(step.Key, army)).Select(step => (Tile: step.Key, Cost: step.Value, Tons: _map.Near(step.Key)
                .Select(near => _townAt.GetValueOrDefault(near)).Where(town => town is not null && !Hostile(town.Owner)).Select(town => town!.Supply).DefaultIfEmpty(0).Max()))
            .Where(step => step.Tons >= Math.Min(need, 40)).OrderBy(step => step.Cost).ThenBy(step => step.Tile).ToList();
        if (best.Count == 0)
        {
            return false;
        }

        Go(army, best[0].Tile);
        Supply(army);
        Hire(army);
        return army.Supply > 0;
    }

    private void GoRound(Stack army)
    {
        Supply(army);
        Hire(army);
        if (army.Units >= 16 || army.Troops >= settings.RecruiterMen)
        {
            Say($"  recruiter {army.Id} is a stack: {army.Units} units, {army.Troops} men");
            _recruiters.Remove(army.Id);
            return;
        }

        if (army.Moves <= 0)
        {
            _reserved.Add(army.Id);
            return;
        }

        var dist = _map.MarchFrom(army.Tile, 160);
        var (goal, best) = (-1, 0.0);
        _rounds.TryGetValue(army.Id, out var last);
        foreach (var (tile, worth) in BestOffers(60))
        {
            // One goal at a time: a new one only when the old one is gone, reached or hopeless.
            var way = _map.Near(tile).Min(near => dist[near]);
            if (way == 0 && (army.Supply * 10_000L / Math.Max(1, army.Troops) >= 15 || (_townAt[tile].Supply == 0 && _townAt[tile].Owner != Me)))
            {
                continue; // we stand there, and what could be hired is hired
            }

            if (tile == last && way <= settings.RecruiterReach && !_claimed.ContainsKey("hire:" + tile))
            {
                goal = tile;
                break;
            }

            if (way <= settings.RecruiterReach && !_claimed.ContainsKey("hire:" + tile) && worth / (8 + way) > best)
            {
                (goal, best) = (tile, worth / (8 + way));
            }
        }

        if (goal < 0)
        {
            if (army.Units >= 5)
            {
                _recruiters.Remove(army.Id); // nothing left in reach: it fights with what it has
            }

            return;
        }

        _claimed["hire:" + goal] = 1;
        _rounds[army.Id] = goal;
        _reserved.Add(army.Id);
        var reach = Reach(army);
        var march = _map.MarchTo(goal);
        if (army.Supply * 100 < army.Troops * 35 / 100 && Refuel(army, reach))
        {
            return; // nobody joins a hungry battalion
        }

        var step = reach.Where(step => !Threatened(step.Key, army)).OrderBy(step => march[step.Key]).ThenBy(step => step.Value).ThenBy(step => step.Key).Select(step => step.Key).FirstOrDefault(-1);
        if (step >= 0 && (march[step] < march[army.Tile] || Threatened(army.Tile, army)))
        {
            Go(army, step);
            Supply(army);
            Hire(army);
        }
    }
}
