namespace IC2.Experiments;

public sealed partial class Strategist
{
    // Lab #17 measured this pace and horizon on Classical Mediterranean only.
    private const double CitiesPerRound = 0.127;
    private readonly List<(int Turn, int Tile)> _recentGains = [];
    private HashSet<string> _previousHomes = new(StringComparer.Ordinal);
    private Route? _preparedRoute;
    private int _preparedUntil;

    private bool KeepsPreparation(Route route) =>
        Guard && route == _preparedRoute && _turn <= _preparedUntil && Unity >= settings.HoldUnity;

    internal static bool CanPrepareFleet(int spare, int unity, int holdUnity, int homes, int turn) =>
        spare >= 4000 && unity >= holdUnity && homes >= 8 && turn <= 460;

    internal static double FleetValue(double rounds, int turn, int homes)
    {
        if (rounds is <= 0 or > 22 || homes >= 334 || turn > 460)
            return 0;

        var urgency = Math.Clamp((334 - homes) / ((480 - turn) * CitiesPerRound) - 1, 0, 1);
        var benefit = Math.Min(12, rounds) * CitiesPerRound * (1 + 0.25 * urgency);
        // 100 ships and one quarter of upkeep. With at least 4,000 spare
        // the lab's cash pressure is always zero for an eligible proposal.
        return benefit - (1300.0 / 1600 * 0.25);
    }

    internal bool UsesFleetPreparation(string scenario) => Guard && scenario == "classical-mediterranean";

    internal static bool NeedsLongCrossing(int board, int land, IEnumerable<IC2.Host.Observation.FleetRow> fleets,
        HashSet<string?> assigned) =>
        board != land && !fleets.Any(f => f.Ships >= 20 && !assigned.Contains(f.Id));

    private Route? ForecastCrossing()
    {
        if (!UsesFleetPreparation(Status().ScenarioId))
            return null;

        // Sample before recruitment and movement so our own orders cannot change the forecast.
        var homes = Homes.ToArray();
        foreach (var town in homes)
            if (_previousHomes.Count > 0 && !_previousHomes.Contains(town.Id))
                _recentGains.Add((_turn, Tile(town)));
        _previousHomes = homes.Select(town => town.Id).ToHashSet(StringComparer.Ordinal);
        _recentGains.RemoveAll(gain => _turn - gain.Turn >= 12);
        if (!CanPrepareFleet(Spare, Unity, settings.HoldUnity, homes.Length, _turn))
            return null;

        int Work(Shore shore) => shore.RivalTowns - Math.Max(2, Math.Min(settings.Leftover, shore.OwnTowns / 6));
        var shores = Shores();
        var from = shores.Values.Where(shore => shore.Stacks.Count >= 2 && !LeavesSoon(shores, shore.Id)
                && _routes.All(r => r.From != shore.Id) && _missions.All(m => m.Route?.From != shore.Id))
            .OrderBy(Work).ThenBy(shore => shore.Id).FirstOrDefault();
        if (from is null)
            return null;

        var share = from.Stacks.Count / (double)shores.Values.Sum(s => s.Stacks.Count);
        var pace = _recentGains.Count(gain => _map.Shores(gain.Tile).Contains(from.Id)) / 12.0;
        var rounds = Work(from) / Math.Max(pace, CitiesPerRound * share);
        var value = FleetValue(rounds, _turn, homes.Length);
        if (value <= 0.15)
            return null;

        var destination = shores.Values.Where(to => to.Id != from.Id && Wanted(shores, to.Id) > 0
                && _routes.All(r => r.To != to.Id) && (to.OwnTowns > 0 || !Hostilities(to.Id)))
            .OrderByDescending(to => to.RivalTowns).ThenBy(to => to.Id).FirstOrDefault();
        if (destination is null || Crossing(from.Id, destination) is not { } crossing)
            return null;

        var assigned = _routes.Concat(_missions.Select(m => m.Route).OfType<Route>()).Select(r => r.Fleet).ToHashSet();
        if (!NeedsLongCrossing(crossing.Board, crossing.Land, _seat.Reads.Fleets(_seat.Token, Me), assigned))
            return null;

        Say($"  forecast crossing {from.Id} to {destination.Id} in {rounds:F1} rounds, net {value:F2} towns");
        return new Route(from.Id, destination.Id, crossing.Board, crossing.Land);
    }

    private void PrepareCrossing(Route? route)
    {
        // Ordinary routes take priority. Recheck after recruitment and mission assignments.
        if (route is null || Spare < 4000 || Unity < settings.HoldUnity ||
            _routes.Any(other => other.From == route.From) || Wanted(Shores(), route.To) == 0)
            return;

        _routes.Add(route);
        Man(route);
        if (route.Fleet is null)
        {
            _routes.Remove(route);
            return;
        }

        _preparedRoute = route;
        _preparedUntil = _turn + 24;
        Say($"  prepared {route.Fleet} for crossing {route.From} to {route.To}");
    }
}
