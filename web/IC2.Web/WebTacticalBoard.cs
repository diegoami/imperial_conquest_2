using IC2.Engine.Presentation;
using IC2.Slice.Screens;

namespace IC2.Web;

/// <summary>Browser labels and human perspective over the shared tactical presentation model.</summary>
public sealed class WebTacticalBoard
{
    private WebTacticalBoard(TacticalBattleViewModel model, int humanSide)
    {
        Model = model;
        HumanSide = humanSide;
    }

    public TacticalBattleViewModel Model { get; }
    public int HumanSide { get; }
    public bool CanOrder => Model.View.SideToMove == HumanSide && !Model.View.IsOver
        && !Model.View.ComputerControlled[HumanSide] && !Model.View.ComputerGeneral[HumanSide];

    public static WebTacticalBoard FromSnapshot(
        GameSession session, TacticalPresentationSnapshot snapshot, string humanNation, int? selectedSlot = null,
        TacticalPlayback? playback = null)
    {
        var display = BattleDisplay.For(snapshot.View, session.State, session.Ruleset, session.World);
        return FromSnapshot(snapshot, display, humanNation, selectedSlot, playback);
    }

    public static WebTacticalBoard FromSnapshot(
        TacticalPresentationSnapshot snapshot, BattleDisplay display, string humanNation, int? selectedSlot = null,
        TacticalPlayback? playback = null)
    {
        var view = snapshot.View;
        var side = humanNation == view.AttackerNationId ? 0
            : humanNation == view.DefenderNationId ? 1
            : throw new ArgumentException("The viewer must belong to one of the forces.", nameof(humanNation));
        var selected = selectedSlot ?? view.Selected;
        if (selected < 0 || selected >= view.Slots.Count || selected / (view.Slots.Count / 2) != side)
            selected = -1;
        var model = TacticalBattleViewModel.FromSnapshot(snapshot, display, selected, frame: playback?.CurrentFrame,
            currentExchange: playback?.CurrentExchange, previousExchange: playback?.PreviousExchange, perspectiveSide: side,
            resolvingHalfRound: playback?.ResolvingHalfRound ?? false, pose: playback?.Pose,
            stage: playback?.Stage ?? TacticalPlaybackStage.Frame);
        return new WebTacticalBoard(model, side);
    }

    public BattleCellView CellAt(int x, int y) => Model.Cells[x * Model.BoardHeight + y];

    public string CellLabel(BattleCellView cell)
    {
        var position = $"Column {cell.X + 1}, row {cell.Y + 1}";
        if (cell.Slot < 0)
            return $"{position}, empty";
        var side = Model.SideOf(cell.Slot) == HumanSide ? "Friendly" : "Enemy";
        var unit = string.Join(", ", Model.InspectionLines(cell.Slot));
        var role = cell.Selected ? ", selected" : cell.Target ? ", target" : string.Empty;
        return $"{position}, {side}: {unit}{role}";
    }
}
