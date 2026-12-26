using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Experiments;
using IC2.Host.Campaigns;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class StrategistReadsTests
{
    [Fact]
    public void Player_reports_hide_slot_boundaries_and_exact_values_even_in_derived_strength()
    {
        var game = Runner.Resolve("classical-mediterranean");
        var state = new GameSession(game.World, game.Ruleset, game.Scenario).State;
        const string viewer = "carthage";
        var unit = new UnitSlot(0, "heavy_infantry", 4000, 9, "test");
        var mine = new ArmyState("a", viewer, 1, 1, 3, 63, 200, 30, null, null, ValueList.Of(unit));
        var enemy = mine with { Id = "b", Nation = "rome", X = 2, Morale = 43 };
        var first = state with
        {
            Armies = ValueList.Of(mine, enemy),
            Nations = ValueList.From(state.Nations.Select(n => n with { Unity = 700 })),
            Cities = ValueList.From(state.Cities.Select(c => c with { Loyalty = 60, SupplyTons = 123 })),
        };
        var current = new CampaignSnapshot("test", 0, first, game.World, game.Ruleset, viewer, false, null,
            new Dictionary<string, PendingPeaceOffer>(), null, new Dictionary<string, SeatState>());
        var reads = new StrategistReads(() => current, viewer, true);
        var full = new StrategistReads(() => current, viewer, false);
        var armies = reads.Armies("", null);
        var cities = reads.CityTable("", new(Compact: true)).Rows;
        var nations = reads.Nations("");
        var force = reads.Force("", "b")!;
        Assert.Equal(9, Assert.Single(reads.Force("", "a")!.Units).Quality);
        Assert.Equal(5, Assert.Single(force.Units).Quality);
        Assert.Equal(65, force.Morale);
        Assert.Equal(65, reads.Force("", "a")!.Morale);
        Assert.Equal(750, reads.Nation("", viewer)!.Nation.Unity);
        Assert.All(reads.CityTable("", new()).Cities, city =>
        {
            Assert.Equal(65, city.Loyalty);
            Assert.Equal(city.Owner == viewer ? 123 : 0, city.SupplyTons);
        });
        Assert.Equal(43, full.Force("", "b")!.Morale);
        Assert.Equal(9, Assert.Single(full.Force("", "b")!.Units).Quality);
        var half = unit with { Troops = 2000, Quality = 1 };
        current = current with { Seq = 1, State = first with
        {
            Armies = ValueList.Of(mine with { Morale = 66 }, enemy with { Morale = 74, Units = ValueList.Of(half, half) }),
            Nations = ValueList.From(first.Nations.Select(n => n with { Unity = 799 })),
            Cities = ValueList.From(first.Cities.Select(c => c with { Loyalty = 69, SupplyTons = c.Owner == viewer ? 123 : 999 })),
        } };
        Assert.Equal(armies, reads.Armies("", null));
        Assert.Equal(nations, reads.Nations(""));
        Assert.Equal(cities, reads.CityTable("", new(Compact: true)).Rows);
        Assert.Equal(force.Units, reads.Force("", "b")!.Units);
        Assert.Equal(2, full.Force("", "b")!.Units.Count);
        Assert.Equal(74, full.Force("", "b")!.Morale);
    }
}
