using IC2.Engine.Model;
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
        && !Model.View.ComputerControlled[HumanSide];

    public static WebTacticalBoard FromView(
        GameSession session, TacticalBattleView view, string humanNation, int? selectedSlot = null)
    {
        var display = BattleDisplay.For(view, session.State, session.Ruleset, session.World);
        var snapshot = new TacticalPresentationSnapshot(view, display.BoardWidth, display.BoardHeight, false,
            ValueList<int>.Empty, ValueList<int>.Empty);
        return FromSnapshot(snapshot, display, humanNation, selectedSlot);
    }

    public static WebTacticalBoard FromSnapshot(
        TacticalPresentationSnapshot snapshot, BattleDisplay display, string humanNation, int? selectedSlot = null)
    {
        var view = snapshot.View;
        var side = humanNation == view.AttackerNationId ? 0
            : humanNation == view.DefenderNationId ? 1
            : throw new ArgumentException("The viewer must belong to one of the forces.", nameof(humanNation));
        var selected = selectedSlot ?? view.Selected;
        if (selected < 0 || selected >= view.Slots.Count || selected / (view.Slots.Count / 2) != side)
            selected = -1;
        var model = TacticalBattleViewModel.FromSnapshot(snapshot, display, selected, perspectiveSide: side);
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
