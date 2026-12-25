using IC2.Experiments;
using IC2.Host.Observation;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class FocusV2Tests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Study_armies_fit_both_campaign_limits(bool evaluation)
    {
        var limits = Runner.Resolve("classical-mediterranean").Ruleset.ArmyManagement;
        var armies = TacticalArena.StudyArmies(true, evaluation);
        Assert.Equal(6, armies.Count);
        Assert.All(armies.Values, army =>
        {
            Assert.InRange(army.TotalTroops, 1, limits.MaxTroopsPerArmy);
            Assert.InRange(army.Units.Count, 1, limits.MaxUnitsPerArmy);
            Assert.True(army.Units.Select(u => u.Quality).Distinct().Count() > 1);
        });
        Assert.True(armies.Values.Select(a => a.Morale).Distinct().Count() > 1);
    }

    private static BattleUnitView Unit(int slot, int x, int y, string type, int moves = 1, int shots = 0) =>
        new(slot, slot < 20 ? "attacker" : "defender", "", type, "", x, y, 2000, 5, 70, moves, shots);

    [Fact]
    public void Four_units_concentrate_on_one_enemy_once_each()
    {
        BattleUnitView[] units = [Unit(0, 2, 1, "heavy_infantry"), Unit(1, 3, 1, "heavy_infantry"),
            Unit(2, 4, 1, "heavy_infantry"), Unit(3, 4, 2, "heavy_cavalry"),
            Unit(20, 3, 2, "light_infantry"), Unit(21, 5, 2, "light_infantry")];
        var orders = new List<FocusGeneral.Order>();
        new FocusGeneral(true).Play(false, true, 6, 14, 12, 3, () => units, orders.Add);
        Assert.Equal(4, orders.Count);
        Assert.Equal(4, orders.Select(o => o.Unit).Distinct().Count());
        Assert.All(orders, o => Assert.Equal(("attack", 20), (o.Action, o.X)));
    }

    [Fact]
    public void An_exposed_archer_steps_out_of_contact_then_shoots()
    {
        BattleUnitView[] units = [Unit(0, 2, 2, "archers", 2, 1) with { Morale = 40 }, Unit(20, 2, 3, "heavy_infantry")];
        var orders = new List<FocusGeneral.Order>();
        new FocusGeneral(true).Play(false, true, 6, 14, 12, 3, () => units, order =>
        {
            orders.Add(order);
            var u = units[0];
            Assert.True(u.Moves > 0);
            units[0] = order.Action == "move" ? u with { X = order.X, Y = order.Y, Moves = u.Moves - 1 }
                : u with { Moves = 0, Shots = 0 };
        });
        Assert.Equal(new[] { "move", "shoot" }, orders.Select(o => o.Action));
        Assert.Equal(1, units[0].Y);
        Assert.Equal(20, orders[1].X);
    }

    [Fact]
    public void Outnumbered_defenders_do_not_send_lone_cavalry_ahead()
    {
        BattleUnitView[] units = [Unit(20, 2, 9, "light_cavalry", 6, 5),
            Unit(0, 2, 4, "archers"), Unit(1, 3, 4, "heavy_infantry")];
        new FocusGeneral(true).Play(false, false, 6, 14, 12, 3, () => units, _ => Assert.Fail("Unexpected sortie"));
    }
}
