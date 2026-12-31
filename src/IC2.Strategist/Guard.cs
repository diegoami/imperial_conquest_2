namespace IC2.Experiments;

public sealed partial class Strategist
{
    // The historical showcases regenerate orders from their seeds.
    internal bool HistoricalShowcase { get; set; }
    internal bool Guard => UseFocusV3 && !HistoricalShowcase;

    // The Strategist issues direct transfers only. The fleet purse is a different source.
    private bool TownInReach(string id)
    {
        var force = _seat.Reads.Force(_seat.Token, id);
        return force != null && TownBeside(_map.At(force.X, force.Y));
    }

    private bool TownBeside(int tile) => _map.Near(tile)
        .Any(t => _townAt.TryGetValue(t, out var c) && (c.Owner == Me || !Hostile(c.Owner)));

    private bool ProjectedDanger(Stack army, CityFact town, int tile)
    {
        if (!Guard || town.Id == _gather) return false;
        // Approximate the original 1..15% attrition from the two visible strengths.
        var ratio = Math.Clamp(6.0 * town.Defence / Math.Max(1, army.Siege), 1, 15);
        var now = Roster(army);
        var projected = now with
        {
            Units = now.Units.Select(u => u with
            { Troops = (int)(u.Troops * (1 - ratio / 100)) }).Where(u => u.Troops > 0).ToArray()
        };
        return _armies.Values.Any(e => e.Nation != Me && (e.Nation == town.Owner || Hostile(e.Nation))
            && _map.Distance(tile, e.Tile) <= settings.AvoidTiles
            && Risk(FocusForecast.Estimate(projected, Roster(e), false, UseFocusV3)));
    }

    private static bool Risk(FocusForecast odds) => odds.Win < 0.55 || odds.OwnRetained < 0.25;

    private bool Interrupt(Stack army, string role)
    {
        if (!Guard || !Threatened(army.Tile, army)) return false;
        var reach = Reach(army);
        void Finish(string reason)
        {
            _reserved.Add(army.Id);
            _recruiters.Remove(army.Id);
            _boarding.Remove(army.Id);
            _following.Remove(army.Id);
            Tally(army, $"guard {role} {reason}");
        }
        foreach (var mate in Mine.Where(b => b.Id != army.Id && !_reserved.Contains(b.Id)
            && !_recruiters.Contains(b.Id) && b.Moves == 0 && b.Units + army.Units <= 20
            && b.Troops + army.Troops <= settings.StackMen && !Threatened(b.Tile, b))
            .OrderByDescending(b => b.Troops).ThenBy(b => b.Id, StringComparer.Ordinal))
        {
            var step = reach.Where(x => _map.Distance(x.Key, mate.Tile) == 1)
                .OrderBy(x => x.Value).ThenBy(x => x.Key).Select(x => x.Key).FirstOrDefault(-1);
            if (step < 0) continue;
            Go(army, step);
            if (Order("join-armies", ("army_id", mate.Id), ("absorbed_army_id", army.Id)))
            {
                Finish("join");
                ReadArmies();
                return true;
            }
            Finish("join-refused");
            ReadArmies();
            return true;
        }

        if (army.Moves <= 0) return false;
        var safe = reach.Where(x => !Threatened(x.Key, army)).OrderBy(x => x.Value)
            .ThenBy(x => x.Key).Select(x => x.Key).FirstOrDefault(-1);
        if (safe >= 0)
        {
            Go(army, safe);
            Finish("escape");
            return true;
        }

        var hostiles = _armies.Values.Where(e => Hostile(e.Nation)).ToArray();
        var enemies = hostiles.Where(e => _map.Distance(army.Tile, e.Tile) <= settings.AvoidTiles).ToArray();
        int Gap(int tile) => enemies.Min(e => _map.Distance(tile, e.Tile));
        var exit = reach.Keys.OrderByDescending(Gap).ThenBy(t => reach[t]).ThenBy(t => t).First();
        // The exit can bring the army within reach of a different hostile force.
        double hold = hostiles.Where(e => _map.Distance(exit, e.Tile) <= settings.AvoidTiles)
            .Min(e => Forecast(army, e, false).OwnRetained);
        foreach (var e in enemies.OrderByDescending(e => Forecast(army, e, true).OwnRetained))
        {
            var odds = Forecast(army, e, true);
            if (odds.OwnRetained <= hold || odds.Win < 0.35) break;
            var step = reach.Where(x => x.Value < army.Moves && _map.Distance(x.Key, e.Tile) == 1)
                .OrderBy(x => x.Value).ThenBy(x => x.Key).Select(x => x.Key).FirstOrDefault(-1);
            if (step < 0) continue;
            Go(army, step);
            bool ok = Order("attack-army", ("army_id", army.Id), ("target_army_id", e.Id));
            Finish(ok ? "counter" : "attack-refused");
            ReadArmies();
            ReadCities();
            ReadNations();
            return true;
        }
        if (exit == army.Tile) return false;
        Go(army, exit);
        Finish("gain-distance");
        return true;
    }
}
