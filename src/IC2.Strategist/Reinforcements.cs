namespace IC2.Experiments;

public sealed partial class Strategist
{
    private string? _depot;
    private int _batchStart;

    // Keep a wave together. Prefer a secure, supplied town on the same landmass
    // as the front so new units can march there without waiting for a fleet.
    private CityFact ReinforcementTown(List<CityFact> fit, CityFact capital)
    {
        bool Secure(CityFact town) => town.Loyalty >= 50 && town.Supply > 0
            && !_armies.Values.Any(a => Hostile(a.Nation) && _map.Distance(a.Tile, Tile(town)) <= 8);
        if (_recruited - _batchStart < 16 && fit.FirstOrDefault(t => t.Id == _depot) is { } current && Secure(current))
            return current;

        var rivals = _cities.Values.Where(t => Hostile(t.Owner)).ToList();
        var destinations = rivals.GroupBy(t => t.Owner).OrderBy(g => _aims.IndexOf(g.Key)).Take(3)
            .SelectMany(group => group).ToList();
        var best = capital;
        var bestScore = 0.0;
        foreach (var town in fit.Where(Secure))
        {
            var tile = Tile(town);
            var shores = _map.Shores(tile).ToHashSet();
            var front = destinations.Where(t => _map.Distance(tile, Tile(t)) <= 35
                && _map.Shores(Tile(t)).Any(shores.Contains)).ToList();
            if (front.Count == 0) continue;
            var distance = front.Min(t => _map.Distance(tile, Tile(t)));
            var support = Mine.Count(a => a.Siege >= 12_000 && _map.Distance(a.Tile, tile) <= 16);
            var score = (1 + Math.Min(front.Count, 8)) / ((6.0 + distance) * (1 + 0.5 * support));
            if (score <= bestScore) continue;
            best = town;
            bestScore = score;
        }

        if (best.Id != _depot) Say($"  reinforcements at {best.Id}");
        _depot = best.Id;
        _batchStart = _recruited;
        return best;
    }
}
