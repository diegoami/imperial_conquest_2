using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Movement.Commands;
using IC2.Engine.Naval.Commands;
using IC2.Engine.Presentation;

namespace IC2.Web;

internal sealed record MapPiece(string Kind, string Id, string Nation, int X, int Y, int Moves);
internal sealed record ReachTile(int X, int Y, int Cost);

internal sealed class OrderPreview(GameSession session)
{
    private readonly CommandDispatcher _dispatcher = new(SystemRegistry.FromEngineAssembly(), session.Ruleset,
        session.World, NullEventSink.Instance);
    private GameState? _lastState;
    private MapPiece? _lastPiece;
    private ReachTile[] _reachable = [];

    public IReadOnlyList<ReachTile> Reachable(MapPiece? piece)
    {
        if (ReferenceEquals(_lastState, session.State) && piece == _lastPiece)
            return _reachable;
        _lastState = session.State;
        _lastPiece = piece;
        _reachable = Calculate(piece).ToArray();
        return _reachable;
    }

    private IEnumerable<ReachTile> Calculate(MapPiece? piece)
    {
        if (piece is null || piece.Kind == "city" || piece.Moves < 1 || piece.Nation != session.State.ActiveNationId)
            yield break;

        var world = session.World;
        var terrain = world.Terrain.Decode(world.Width, world.Height);
        var types = world.TileTypes.ToDictionary(tile => tile.Code);
        var ports = session.State.Cities.Select(city => (city.X, city.Y)).ToHashSet();
        // Positive-cost movement can enter at most one tile per move. If a future rule
        // permits zero-cost tiles, the engine still decides every tile on the board.
        var limit = world.TileTypes.All(tile => session.Ruleset.MoveCostFor(tile.Id) > 0) &&
            session.Ruleset.Economy.Weather.RoughSeaMoveCost > 0 ? piece.Moves : Math.Max(world.Width, world.Height);
        for (var y = Math.Max(0, piece.Y - limit); y <= Math.Min(world.Height - 1, piece.Y + limit); y++)
        for (var x = Math.Max(0, piece.X - limit); x <= Math.Min(world.Width - 1, piece.X + limit); x++)
        {
            if ((x, y) == (piece.X, piece.Y))
                continue;
            var tile = types[terrain[y * world.Width + x]];
            ICommand command;
            if (piece.Kind == "army")
            {
                if (!tile.PassableByArmies || ports.Contains((x, y)))
                    continue;
                command = new MoveArmyCommand(piece.Nation, piece.Id, x, y, MoveWalkPolicy.HumanSecondWalk);
            }
            else
            {
                if (!tile.PassableByFleets && !ports.Contains((x, y)))
                    continue;
                command = new MoveFleetCommand(piece.Nation, piece.Id, x, y, MoveWalkPolicy.HumanSecondWalk);
            }

            var result = _dispatcher.Dispatch(session.State, command);
            if (result.IsRejected)
                continue;
            if (result.Events.OfType<ArmyMoved>().FirstOrDefault() is { } army && (army.ToX, army.ToY) == (x, y))
                yield return new(x, y, army.MovesSpent);
            if (result.State.FleetById(piece.Id) is { } fleet && piece.Kind == "fleet" && (fleet.X, fleet.Y) == (x, y))
                yield return new(x, y, piece.Moves - fleet.Moves);
        }
    }

    public GridPoint[] Path(MapPiece piece, ReachTile tile)
    {
        var state = session.State;
        var save = new SaveGame(GameDataSchema.CurrentVersion, "preview", "Preview",
            state.ScenarioId, state.WorldId, state.RulesetId, state);
        var simulation = new GameSession(session.World, session.Ruleset, session.Scenario, save);
        var result = simulation.Submit(Command(piece, tile));
        return result.StrategicTimeline.Steps.SelectMany(step => step.Routes)
            .Where(route => route.EntityId == piece.Id)
            .SelectMany(route => route.EnteredCells).ToArray();
    }

    public static string Command(MapPiece piece, ReachTile tile) =>
        $"{(piece.Kind == "army" ? "move" : "move-fleet")} {piece.Id} {tile.X} {tile.Y}";
}
