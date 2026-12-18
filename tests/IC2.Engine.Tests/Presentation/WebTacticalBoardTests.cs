using IC2.Engine.Presentation;
using IC2.Web;
using Xunit;
using ModelTestPaths = IC2.Engine.Tests.Model.TestPaths;

namespace IC2.Engine.Tests.Presentation;

public sealed class WebTacticalBoardTests
{
    [Fact]
    public void Player_attack_projects_the_complete_board_and_rosters_then_reconciles_a_target_after_undo()
    {
        var toy = TacticalSessionTestbed.Toy;
        var session = new GameSession(toy.World, toy.Ruleset, toy.Scenario) { HumanBattles = HumanBattleMode.Tactical };
        session.TacticalUndoEnabled = true;
        var orders = File.ReadAllLines(Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "cli", "tactical-battle.txt"));
        session.Submit(orders[0]);
        var opening = session.Submit(orders[1]).OpenBattleView!;
        var board = WebTacticalBoard.FromView(session, opening, "north");

        Assert.Equal(0, board.HumanSide);
        Assert.Equal(14, board.Model.BoardWidth);
        Assert.Equal(12, board.Model.BoardHeight);
        Assert.Equal(168, board.Model.Cells.Select(cell => (cell.X, cell.Y)).Distinct().Count());
        Assert.Equal(40, board.Model.View.Slots.Count);
        Assert.Equal(2, board.Model.FriendlyRows.Count);
        Assert.Single(board.Model.EnemyRows);
        Assert.Contains("to place units", board.Model.CaptionPhase);

        foreach (var order in orders.Skip(2).TakeWhile(order => !order.StartsWith("battle attack ", StringComparison.Ordinal)))
            session.Submit(order);
        var targeted = session.BattleAttack(0, 20).OpenBattleView!;
        var combat = WebTacticalBoard.FromView(session, targeted, "north", selectedSlot: 0);
        var actor = Assert.Single(combat.Model.Cells, cell => cell.Selected);
        var target = Assert.Single(combat.Model.Cells, cell => cell.Target);
        Assert.Contains("Friendly", combat.CellLabel(actor));
        Assert.Contains("selected", combat.CellLabel(actor));
        Assert.Contains("Enemy", combat.CellLabel(target));
        Assert.Equal(20, target.Slot);

        var rewound = session.BattleUndo();
        Assert.True(rewound.TacticalRewound);
        var reconciled = WebTacticalBoard.FromView(session, rewound.OpenBattleView!, "north");
        Assert.DoesNotContain(reconciled.Model.Cells, cell => cell.Selected || cell.Target);
    }

    [Fact]
    public void AI_interruption_uses_the_human_defender_perspective()
    {
        var session = TacticalSessionTestbed.ToySession(HumanBattleMode.Tactical, armies: TacticalSessionTestbed.WeakAttacker());
        session.Submit("declare-war south");
        var view = session.Submit("end").OpenBattleView!;
        var board = WebTacticalBoard.FromView(session, view, "north", selectedSlot: 0);

        Assert.Equal(1, board.HumanSide);
        Assert.True(board.CanOrder);
        Assert.Equal(-1, board.Model.SelectedSlot);
        Assert.Equal(20, Assert.Single(board.Model.FriendlyRows).Slot);
        Assert.Equal(0, Assert.Single(board.Model.EnemyRows).Slot);
        var defender = Assert.Single(board.Model.Cells, cell => cell.Slot == 20);
        Assert.Contains("Friendly", board.CellLabel(board.CellAt(defender.X, defender.Y)));
    }
}
