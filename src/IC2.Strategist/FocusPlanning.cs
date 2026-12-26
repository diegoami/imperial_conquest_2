using IC2.Host.Observation;

namespace IC2.Experiments;

public sealed partial class Strategist
{
    // One snapshot of the seat's visible rosters. Repeated movement probes share a forecast.
    private readonly Dictionary<string, ForceView> _rosters = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Own, string Enemy, bool Attack), FocusForecast> _forecasts = [];

    private void ForgetFormations()
    {
        _rosters.Clear();
        _forecasts.Clear();
    }

    private ForceView Roster(Stack army)
    {
        if (!_rosters.TryGetValue(army.Id, out var force))
            _rosters[army.Id] = force = _seat.Reads.Force(_seat.Token, army.Id)
                ?? throw new InvalidOperationException($"Missing visible army {army.Id}");
        return force;
    }

    private FocusForecast Forecast(Stack army, Stack enemy, bool attack)
    {
        var key = (army.Id, enemy.Id, attack);
        if (!_forecasts.TryGetValue(key, out var value))
            _forecasts[key] = value = FocusForecast.Estimate(Roster(army), Roster(enemy), attack, UseFocusV3);
        return value;
    }

    private bool Precious(Stack army) => army.Troops * 2 >= Mine.Sum(a => a.Troops)
        || Roster(army).Units.Any(u => u.Quality >= 8 && u.Troops >= 3000);

    private bool CapitalDanger(Stack other) => _own.CapitalCityId is { } id && _cities.TryGetValue(id, out var capital)
        && _map.Distance(other.Tile, Tile(capital)) <= 8;

    private bool Dangerous(Stack army, Stack other)
    {
        if (!FocusPlanning) return other.Field > army.Field * settings.AvoidRatio;
        var defence = Forecast(army, other, false);
        var siege = Roles ? 1 - Hunter(army) : 0;
        return defence.DestructionRisk > 0.45 - 0.18 * siege || defence.OwnRetained < 0.25 + 0.18 * siege;
    }

    private double StrikeValue(Stack army, Stack other)
    {
        if (!FocusPlanning) return other.Field;
        var odds = Forecast(army, other, true);
        return other.Troops * (1 - odds.EnemyRetained) - army.Troops * (1 - odds.OwnRetained)
            + (CapitalDanger(other) ? 50000 : 0);
    }

    // A depleted army can recover by meeting a compatible stack before the next merge pass.
    private bool Regroup(Stack army, Dictionary<int, int> reach)
    {
        if (army.Units >= settings.MarchUnits || !Threatened(army.Tile, army)) return false;
        var mates = Mine.Where(a => a != army && !_recruiters.Contains(a.Id) && a.Units < settings.MarchUnits
            && a.Units + army.Units <= 20 && a.Troops + army.Troops <= settings.StackMen
            && _map.Distance(army.Tile, a.Tile) <= 11).OrderByDescending(a => a.Troops);
        foreach (var mate in mates)
        {
            var step = reach.Where(s => _map.Distance(s.Key, mate.Tile) == 1 && !Threatened(s.Key, army))
                .OrderBy(s => s.Value).ThenBy(s => s.Key).Select(s => (int?)s.Key).FirstOrDefault();
            if (step is null) continue;
            Go(army, step.Value);
            Supply(army);
            return true;
        }
        return false;
    }
}
