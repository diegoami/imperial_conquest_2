using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Model;
using Xunit;
using static IC2.Engine.Tests.Battle.Tactical.TacticalTestbed;

namespace IC2.Engine.Tests.Battle.Tactical;

public sealed class StackedTargetTests
{
    private sealed class Midpoint : IBattleDraws
    {
        public int Random(int n) => n / 2;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Focus_can_shoot_an_enemy_under_a_friendly_marker(bool v3)
    {
        // Defenders have higher slots, so the friendly defender hides attacker 0.
        var board = Arena(new[] { (0, Unit(HI, 4, 4, 5000)), (D0, Unit(LI, 4, 4, 5000, moves: 0)),
            (D0 + 1, Unit(AR, 4, 6, 3500, moves: 1, shots: 1)) }, sideToMove: 1);
        ITacticalGeneral focus = v3 ? new FocusV3(true) : new ImprovedComputerGeneral(true);
        var moved = focus.Move(board, Context, new Midpoint());
        Assert.Contains(moved.Log, e => e is TacticalShotEvent { Target: 0 });
    }

    [Fact]
    public void Moving_off_a_stack_leaves_an_enterable_cell_despite_the_remaining_unit()
    {
        var board = Arena((0, Unit(HI, 4, 4, 5000)), (1, Unit(HI, 4, 4, 5000)),
            (D0, Unit(LI, 4, 5, 5000)));
        var departure = TacticalOrders.Move(board, 1, 5, 4, Context, NoDraws.Instance);
        Assert.True(departure.Accepted);
        Assert.Equal(TacticalIcon.Empty, GridAt(departure.State, 4, 4));
        var reply = TacticalHalfRound.End(departure.State, Context, NoDraws.Instance);
        var arrival = TacticalOrders.Move(reply, D0, 4, 4, Context, NoDraws.Instance);
        Assert.True(arrival.Accepted);
        Assert.All(new[] { arrival.State.Slots[0], arrival.State.Slots[D0] }, unit =>
        {
            Assert.True(unit.IsLive);
            Assert.Equal((4, 4), (unit.X, unit.Y));
        });
        Assert.False(TacticalOrders.SetTarget(arrival.State, D0, 0, Context).Accepted);
    }

    [Fact]
    public void Focus_cannot_melee_at_zero_distance_but_the_computer_can_break_the_overlap()
    {
        var board = CoincidentUnits();
        var draws = new Midpoint();
        var focus = new FocusV3(true).Move(board, Context, draws);
        Assert.Equal(TacticalSlot.NoTarget, focus.Slots[0].Target);
        Assert.Equal((4, 4), (focus.Slots[0].X, focus.Slots[0].Y));
        var reply = TacticalHalfRound.End(focus, Context, draws);
        var moved = new ComputerGeneral().Move(reply, Context, draws);
        Assert.NotEqual((4, 4), (moved.Slots[D0].X, moved.Slots[D0].Y));
        Assert.Equal(0, moved.Slots[D0].Target);
    }

    private static TacticalBattleState CoincidentUnits() =>
        Arena(new[] { (0, Unit(HI, 4, 4, 5000, shots: 0)), (D0, Unit(HI, 4, 4, 5000, shots: 0)) },
            defenderComputer: true);

    [Fact]
    public void Two_Focus_sides_can_stall_until_the_automation_budget_throws()
    {
        // Stress case only. The Strategist normally faces the original Computer general.
        Assert.Throws<TacticalAutomationLimitException>(() =>
            TacticalDriver.Run(CoincidentUnits(), Context, new Midpoint(), new FocusV3(true),
                automaticHalfRoundLimit: 1000, automatedHumanSide: 0));
        var improved = TacticalContext.From(GameDataRepository.Load(TestPaths.DataRoot).RulesetById("improved")!);
        var end = TacticalDriver.Run(CoincidentUnits(), improved, new Midpoint(), new FocusV3(true),
            automaticHalfRoundLimit: 1000, automatedHumanSide: 0);
        Assert.True(end.IsOver);
        Assert.False(end.Capped);
        Assert.True(end.Counter < 100);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Improved_Focus_separates_overlapping_enemies_and_restores_both_icons(bool v3)
    {
        var improved = TacticalContext.From(GameDataRepository.Load(TestPaths.DataRoot).RulesetById("improved")!);
        ITacticalGeneral focus = v3 ? new FocusV3(true) : new ImprovedComputerGeneral(true);
        var moved = focus.Move(CoincidentUnits(), improved, new Midpoint());
        Assert.NotEqual((4, 4), (moved.Slots[0].X, moved.Slots[0].Y));
        Assert.Equal(D0, moved.Slots[0].Target);
        AssertGridMatchesSlots(moved);
    }
}
