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
        var opening = session.Submit(orders[1]);
        var board = WebTacticalBoard.FromSnapshot(session, opening.TacticalTimeline[^1].After, "north");
        Assert.Equal(opening.OpenBattleView, board.Model.View);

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
        var targeted = session.BattleAttack(0, 20);
        var combat = WebTacticalBoard.FromSnapshot(session, targeted.TacticalTimeline[^1].After, "north", selectedSlot: 0);
        var actor = Assert.Single(combat.Model.Cells, cell => cell.Selected);
        var target = Assert.Single(combat.Model.Cells, cell => cell.Target);
        Assert.Contains("Friendly", combat.CellLabel(actor));
        Assert.Contains("selected", combat.CellLabel(actor));
        Assert.Contains("Enemy", combat.CellLabel(target));
        Assert.Equal(20, target.Slot);

        var rewound = session.BattleUndo();
        Assert.True(rewound.TacticalRewound);
        var reconciled = WebTacticalBoard.FromSnapshot(session, rewound.TacticalTimeline[^1].After, "north");
        Assert.DoesNotContain(reconciled.Model.Cells, cell => cell.Selected || cell.Target);
    }

    [Fact]
    public void AI_interruption_uses_the_human_defender_perspective()
    {
        var session = TacticalSessionTestbed.ToySession(HumanBattleMode.Tactical, armies: TacticalSessionTestbed.WeakAttacker());
        session.Submit("declare-war south");
        var output = session.Submit("end");
        var board = WebTacticalBoard.FromSnapshot(session, output.TacticalTimeline[^1].After, "north", selectedSlot: 0);
        Assert.Equal(output.OpenBattleView, board.Model.View);

        Assert.Equal(1, board.HumanSide);
        Assert.True(board.CanOrder);
        Assert.Equal(-1, board.Model.SelectedSlot);
        Assert.Equal(20, Assert.Single(board.Model.FriendlyRows).Slot);
        Assert.Equal(0, Assert.Single(board.Model.EnemyRows).Slot);
        var defender = Assert.Single(board.Model.Cells, cell => cell.Slot == 20);
        Assert.Contains("Friendly", board.CellLabel(board.CellAt(defender.X, defender.Y)));
    }

    [Fact]
    public void Pending_general_placements_are_off_the_board_even_with_retained_coordinates()
    {
        var session = TacticalSessionTestbed.ToySession(HumanBattleMode.Tactical);
        var output = session.Submit("attack-army north-army-1 south-army-1");
        var pending = Assert.Single(output.TacticalTimeline, frame => frame.After.PendingPlacementSlots.Count > 0).After;
        var board = WebTacticalBoard.FromSnapshot(session, pending, "north");

        Assert.All(pending.PendingPlacementSlots, slot =>
        {
            var unit = pending.View.Slots[slot];
            Assert.True(unit.IsLive);
            Assert.NotEqual(slot, board.Model.SlotAt(unit.X, unit.Y));
        });
    }
}
