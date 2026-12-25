using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Naval;
using IC2.Engine.Presentation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private OrderPreview? _orderPreview;
    private DotNetObjectReference<App>? _mapInterop;
    private MapPiece? _selected;
    private MapPiece? _inspected;
    private bool _inspectList;
    private MapPiece[] _stack = [];
    private ReachTile? _draft;
    private GridPoint[] _draftPath = [];
    private GridPoint[]? _landingTiles;
    private GridPoint? _landingTarget;
    private int _moveMaximum;
    private sealed record MapHit(int X, int Y, string? Kind, string? Id);

    private IEnumerable<MapPiece> Forces =>
        _session!.State.Armies.Where(army => !army.IsEmbarked)
            .Select(army => new MapPiece("army", army.Id, army.Nation, army.X, army.Y, army.Moves))
        .Concat(_session.State.Fleets.Where(fleet => !fleet.IsUnderConstruction)
            .Select(fleet => new MapPiece("fleet", fleet.Id, fleet.Nation, fleet.X, fleet.Y, fleet.Moves)));

    private IEnumerable<MapPiece> Pieces => Forces.Concat(_session!.State.Cities
        .Select(city => new MapPiece("city", city.Id, city.Owner, city.X, city.Y, 0)));

    private MapPiece? Inspected => _inspected ?? _selected;
    private string NationName(string id) => _session!.State.NationById(id)?.Name ?? id;
    private string PieceName(MapPiece piece) => piece.Kind switch
    {
        "city" => _session!.State.CityById(piece.Id)?.Name ?? piece.Id,
        "fleet" => "Fleet",
        _ => "Army"
    };

    private void AttachSession(GameSession session, SavePreferences? preferences = null)
    {
        ResetBattleFlow();
        _session = session;
        _writeAutoOnDraw = false;
        _turnStartForces = preferences?.TurnStartForces ?? TurnStartForces(session.State);
        _turnStartTreasury = preferences?.TurnStartTreasury ?? CurrentTreasury;
        _reports.Clear();
        CloseReport();
        _selectedReport = null;
        _currentPin = 0;
        _answeredOfferTurn = -1;
        _realm = true;
        _dockOpen = true;
        _inspectingNation = null;
        _diplomacyConfirmation = null;
        _session.StrategicUndoEnabled = true;
        _session.TacticalUndoEnabled = true;
        _orderPreview = new OrderPreview(_session);
        _selected = null;
        RefreshSelection();
    }

    private void RefreshSelection(bool resetMeter = true)
    {
        var current = _selected;
        _selected = current is null ? null : Pieces.FirstOrDefault(piece => piece.Id == current.Id &&
            piece.Kind == current.Kind && piece.Nation == HumanNation);
        if (_selected is null)
        {
            _selected = Forces.FirstOrDefault(piece => piece.Nation == HumanNation);
            resetMeter = true;
        }
        _inspected = null;
        _inspectList = false;
        _stack = [];
        ClearDraft();
        if (resetMeter && _selected is { } selection)
            _moveMaximum = selection.Moves;
    }

    private void ChooseForce(ChangeEventArgs args)
    {
        var piece = Forces.FirstOrDefault(piece => piece.Id == args.Value?.ToString() && piece.Nation == HumanNation);
        if (piece is not null)
            InspectPiece(piece, true);
        else
        {
            _selected = _inspected = null;
            _inspectList = false;
        }
        _stack = [];
        ClearDraft();
    }

    private void InspectPiece(MapPiece piece, bool selectOwn)
    {
        _realm = false;
        _dockOpen = true;
        CloseReport();
        _inspected = piece;
        _inspectList = false;
        if (selectOwn && piece.Nation == HumanNation)
        {
            _selected = piece;
            _moveMaximum = piece.Moves;
        }
        ClearDraft();
        _message = string.Empty;
    }

    private async Task PickTile(MouseEventArgs mouse)
    {
        if (DemoActive || _turnInProgress || BattleVisible)
            return;
        var tile = await JS.InvokeAsync<MapHit?>("ic2Map.hit", _canvas, mouse.ClientX, mouse.ClientY, _landingTiles is not null);
        if (tile is null)
            return;
        ChooseTile(tile.X, tile.Y, tile.Kind, tile.Id);
    }

    [JSInvokable]
    public Task ChooseMapTile(int x, int y) => InvokeAsync(() =>
    {
        if (!DemoActive && !_turnInProgress && !BattleVisible)
        {
            ChooseTile(x, y);
            StateHasChanged();
        }
    });

    private void ChooseTile(int x, int y, string? kind = null, string? id = null)
    {
        if (_landingTiles is { } landingTiles)
        {
            var target = new GridPoint(x, y);
            if (!landingTiles.Contains(target))
            {
                _landingTarget = null;
                _message = "Choose a highlighted landing tile near the fleet.";
            }
            else if (_landingTarget == target)
            {
                LandArmy();
            }
            else
            {
                _landingTarget = target;
                _message = "Choose the same tile again to land the army.";
            }
            return;
        }
        var pieces = Pieces.Where(piece => (piece.X, piece.Y) == (x, y)).ToArray();
        var clicked = pieces.FirstOrDefault(piece => piece.Kind == kind && piece.Id == id);
        if (clicked is { Kind: "city" })
        {
            _stack = [];
            InspectPiece(clicked, true);
            return;
        }
        _stack = pieces.Where(piece => piece.Kind != "city").ToArray();
        if (_stack.Length > 1)
        {
            _realm = false;
            _dockOpen = true;
            CloseReport();
            _inspected = null;
            _inspectList = false;
            ClearDraft();
            _message = "Choose a force on this tile.";
        }
        else if ((clicked ?? pieces.FirstOrDefault()) is { } piece)
        {
            InspectPiece(piece, !IsEmbarkTarget(piece));
        }
        else if (_draft is { } draft && (draft.X, draft.Y) == (x, y))
        {
            Issue();
        }
        else
        {
            _inspected = null;
            _inspectList = false;
            PreviewMove(x, y);
        }
    }

    private bool IsEmbarkTarget(MapPiece target) =>
        !_turnInProgress && !_session!.IsGameOver &&
        _selected is { Kind: "army", Moves: > 0 } army && army.Nation == _session.State.ActiveNationId &&
        target.Kind == "fleet" && target.Nation == army.Nation &&
        _session.State.FleetById(target.Id) is { IsCarryingArmy: false, IsUnderConstruction: false } &&
        LandingTile.ChebyshevDistance(new GridPoint(army.X, army.Y), new GridPoint(target.X, target.Y)) <=
        _session.Ruleset.Economy.CommandAdjacencyRadiusTiles;

    private void PreviewStackEmbark(MapPiece fleet)
    {
        if (!IsEmbarkTarget(fleet))
            return;
        _stack = [];
        InspectPiece(fleet, false);
    }

    private async Task InspectTile(MouseEventArgs mouse)
    {
        if (DemoActive || _turnInProgress)
            return;
        var tile = await JS.InvokeAsync<MapHit?>("ic2Map.hit", _canvas, mouse.ClientX, mouse.ClientY);
        if (tile is null)
            return;
        var pieces = Pieces.Where(piece => (piece.X, piece.Y) == (tile.X, tile.Y)).ToArray();
        var clicked = pieces.FirstOrDefault(piece => piece.Kind == tile.Kind && piece.Id == tile.Id);
        if ((clicked ?? pieces.FirstOrDefault()) is { } piece)
        {
            _stack = piece.Kind == "city" ? [] : pieces.Where(candidate => candidate.Kind != "city").ToArray();
            InspectPiece(piece, false);
            _inspectList = piece.Kind == "city" || (piece.Kind == "army" && piece.Nation == HumanNation);
        }
        else
            _message = $"Tile ({tile.X}, {tile.Y}).";
    }

    private void ClearDraft()
    {
        _draft = null;
        _draftPath = [];
        _landingTiles = null;
        _landingTarget = null;
    }

    private string MovementRefusal(int x, int y)
    {
        var world = _session!.World;
        if (x < 0 || x >= world.Width || y < 0 || y >= world.Height)
            return "Outside the map. Choose a tile inside the world.";
        var terrain = world.Terrain.Decode(world.Width, world.Height);
        var tile = world.TileTypeByCode(terrain[y * world.Width + x]);
        if (_selected?.Kind == "army" && tile?.PassableByArmies == false)
            return "Sea: armies cannot enter. Embark from a port with a fleet.";
        if (_selected?.Kind == "fleet" && tile?.PassableByFleets == false)
            return "Land: fleets need water or a reachable port.";
        return "This destination cannot be reached this turn. Choose a nearer or unobstructed tile.";
    }

    private void PreviewMove(int x, int y)
    {
        ClearDraft();
        if (_selected is not { Kind: not "city" } selection)
            return;
        _realm = false;
        _dockOpen = true;
        CloseReport();
        _draft = _orderPreview!.Reachable(selection).FirstOrDefault(tile => (tile.X, tile.Y) == (x, y));
        if (_draft is null)
        {
            _message = MovementRefusal(x, y);
            return;
        }
        _draftPath = _orderPreview.Path(selection, _draft);
        _message = "Choose the same tile again to issue the move.";
    }

    [JSInvokable]
    public GridPoint[] HoverPath(int x, int y)
    {
        var selection = _selected;
        if (selection is null)
            return [];
        var tile = _orderPreview!.Reachable(selection).FirstOrDefault(tile => (tile.X, tile.Y) == (x, y));
        return tile is null ? [] : _orderPreview.Path(selection, tile);
    }

    private void Issue()
    {
        if (_turnInProgress || _selected is not { } piece || _draft is not { } tile || _session!.IsGameOver)
            return;
        var current = _orderPreview!.Reachable(piece).FirstOrDefault(candidate => (candidate.X, candidate.Y) == (tile.X, tile.Y));
        if (current is null)
        {
            ClearDraft();
            _message = MovementRefusal(tile.X, tile.Y);
            return;
        }
        var output = SubmitWithSound(session => session.Submit(OrderPreview.Command(piece, current)));
        _message = string.Join('\n', output.Lines);
        RefreshSelection(resetMeter: false);
    }

    private void Undo()
    {
        if (_turnInProgress || !_session!.CanUndoStrategic)
            return;
        var output = _session.StrategicUndo();
        StopSound();
        _answeredOfferTurn = -1;
        RefreshSelection();
        _message = string.Join('\n', output.Lines);
    }

    private void SubmitProduction(string command)
    {
        if (_turnInProgress || _selected is not { Kind: "city" } city ||
            city.Nation != _session!.State.ActiveNationId || _session.IsGameOver)
            return;
        var output = _session.Submit(command);
        _message = string.Join('\n', output.Lines);
        RefreshSelection();
    }

    private bool CanSubmitForceOrder(MapPiece piece) =>
        !_turnInProgress && !_inspectList && !_session!.IsGameOver && _selected == piece && Inspected == piece &&
        _session.State.ActiveNationId == piece.Nation;

    private void SubmitForceOrder(MapPiece piece, string command)
    {
        if (!CanSubmitForceOrder(piece))
            return;
        var output = _session!.Submit(command);
        _message = string.Join('\n', output.Lines);
        RefreshSelection(resetMeter: false);
    }

    private void SubmitForceTransfer(MapPiece piece, IReadOnlyList<string> commands)
    {
        if (!CanSubmitForceOrder(piece) || commands.Count == 0)
            return;
        var draft = _session!.BeginDialogEdit(piece.Kind == "army" ? DialogEditKind.Army : DialogEditKind.Fleet);
        var preview = draft.ReplacePlan(commands);
        if (preview.Accepted)
            CommitForceDraft(piece, draft);
        else
            _message = string.Join('\n', preview.Output.Lines);
    }

    private void CommitForceDraft(MapPiece piece, DialogCommandDraft draft)
    {
        if (!CanSubmitForceOrder(piece) || !draft.HasChanges)
            return;
        var result = draft.Commit();
        _message = string.Join('\n', result.Output.Lines);
        if (result.Accepted)
            RefreshSelection(resetMeter: false);
    }

    private string? LandingArmyId => _selected is { Kind: "fleet" } fleet && CanSubmitForceOrder(fleet)
        ? _session!.State.FleetById(fleet.Id)?.CarriedArmyId
        : null;

    private async Task BeginLanding()
    {
        if (LandingArmyId is null || _selected is not { } fleet)
            return;
        ClearDraft();
        var radius = _session!.Ruleset.Economy.CommandAdjacencyRadiusTiles;
        var tiles = new List<GridPoint>();
        for (var y = fleet.Y - radius; y <= fleet.Y + radius; y++)
        {
            for (var x = fleet.X - radius; x <= fleet.X + radius; x++)
            {
                var target = new GridPoint(x, y);
                if (LandingTile.IsPassableForArmy(target, _session.World))
                    tiles.Add(target);
            }
        }
        if (tiles.Count == 0)
        {
            _message = "Move the fleet nearer to land before landing the army.";
            return;
        }
        _landingTiles = tiles.ToArray();
        _dockOpen = false;
        _message = string.Empty;
        await _canvas.FocusAsync();
    }

    private void CancelLanding()
    {
        if (_landingTiles is null)
            return;
        ClearDraft();
        _message = string.Empty;
    }

    private void LandArmy()
    {
        if (LandingArmyId is not { } armyId || _landingTarget is not { } target)
            return;
        var output = SubmitWithSound(session => session.Submit($"disembark-army {armyId} {target.X} {target.Y}"));
        _message = string.Join('\n', output.Lines);
        RefreshSelection(resetMeter: false);
    }
}
