namespace IC2.Experiments;

public sealed partial class Strategist
{
    // Per-seat plans and decisions outlive a turn. The current seat, map caches, and diagnostics are rebuilt.
    internal sealed record Memory(
        CityFact[] Cities, Dictionary<string, string> Founders, Dictionary<string, string> Goals,
        string[] Held, RaidMemory[] Raids, int Named, int Recruited, string[] Aims, string? Gather,
        Dictionary<string, string> TrainAim, string[] IdleStacks, int IdleTurns,
        RouteMemory[] Routes, MissionMemory[] Missions, string[] Following, string[] Boarding,
        string[] Recruiters, Dictionary<string, int> RecruiterRounds, string? Depot, int BatchStart);

    internal sealed record RaidMemory(int Turn, int Tile);

    internal sealed record MissionMemory(string Target, string Owner, string Stack, RouteMemory? Route, int Begun);

    internal sealed record RouteMemory(int From, int To, int Board, int Land, string? Fleet, string? Target);

    private static RouteMemory SaveRoute(Route route) =>
        new(route.From, route.To, route.Board, route.Land, route.Fleet, route.Target);

    private static Route LoadRoute(RouteMemory route) =>
        new(route.From, route.To, route.Board, route.Land) { Fleet = route.Fleet, Target = route.Target };

    internal Memory CaptureMemory() => new(
        [.. _cities.Values], new(_founders), new(_goals), [.. _held],
        [.. _raids.Select(raid => new RaidMemory(raid.Turn, raid.Tile))], _named, _recruited, [.. _aims], _gather,
        new(_trainAim), [.. _lazy], _idleTurns,
        [.. _routes.Select(SaveRoute)],
        [.. _missions.Select(mission => new MissionMemory(mission.Target, mission.Owner, mission.Stack,
            mission.Route is { } route ? SaveRoute(route) : null, mission.Begun))],
        [.. _following], [.. _boarding], [.. _recruiters], new(_rounds), _depot, _batchStart);

    internal void RestoreMemory(Memory memory)
    {
        // Retain the city ordering for decisions with tied scores. The first turn refreshes the city values.
        foreach (var city in memory.Cities) _cities.Add(city.Id, city);
        _founders = new(memory.Founders, StringComparer.Ordinal);
        foreach (var goal in memory.Goals) _goals.Add(goal.Key, goal.Value);
        _held = [.. memory.Held];
        _raids.AddRange(memory.Raids.Select(raid => (raid.Turn, raid.Tile)));
        _named = memory.Named;
        _recruited = memory.Recruited;
        _aims = [.. memory.Aims];
        _gather = memory.Gather;
        foreach (var aim in memory.TrainAim) _trainAim.Add(aim.Key, aim.Value);
        _lazy.UnionWith(memory.IdleStacks);
        _idleTurns = memory.IdleTurns;
        _routes.AddRange(memory.Routes.Select(LoadRoute));
        _missions.AddRange(memory.Missions.Select(mission => new Mission(
            mission.Target, mission.Owner, mission.Stack, mission.Route is { } route ? LoadRoute(route) : null, mission.Begun)));
        _following.UnionWith(memory.Following);
        _boarding.UnionWith(memory.Boarding);
        _recruiters.UnionWith(memory.Recruiters);
        foreach (var round in memory.RecruiterRounds) _rounds.Add(round.Key, round.Value);
        _depot = memory.Depot;
        _batchStart = memory.BatchStart;
    }
}
