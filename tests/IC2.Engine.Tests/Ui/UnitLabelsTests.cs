using IC2.Engine.Model;
using IC2.Engine.Tests.Core;
using IC2.Slice.UI;
using Xunit;

namespace IC2.Engine.Tests.Ui;

public sealed class UnitLabelsTests
{
    private static ArmyState Army(string id, string nation) => new(
        id, nation, X: 1, Y: 1, Moves: 0, Morale: 60, Money: 0, SupplyTons: 0,
        CoveredTileCode: null, AboardFleetId: null, Units: ValueList<UnitSlot>.Empty);

    private static FleetState Fleet(string id, string nation) => new(
        id, nation, X: 1, Y: 1, Moves: 0, Ships: 10, ConditionPercent: 100, Money: 0, SupplyTons: 0,
        ConstructionTicksRemaining: null, BuildCityId: null, CarriedArmyId: null, CoveredTileCode: null);

    private static GameState State(ArmyState[] armies, FleetState[] fleets) =>
        CoreTestbed.InitialState() with
        {
            Armies = ValueList.From(armies),
            Fleets = ValueList.From(fleets),
        };

    [Fact]
    public void Armies_and_fleets_are_numbered_per_nation_in_table_order()
    {
        var state = State(
            new[] { Army("rome-army-1", "rome"), Army("carthage-army-1", "carthage"), Army("rome-army-2", "rome") },
            new[] { Fleet("rome-fleet-1", "rome"), Fleet("carthage-fleet-1", "carthage"), Fleet("rome-fleet-2", "rome") });

        Assert.Equal("Army-1", UnitLabels.Army(state, "rome-army-1"));
        Assert.Equal("Army-2", UnitLabels.Army(state, "rome-army-2"));
        Assert.Equal("Army-1", UnitLabels.Army(state, "carthage-army-1"));
        Assert.Equal("Fleet-1", UnitLabels.Fleet(state, "rome-fleet-1"));
        Assert.Equal("Fleet-2", UnitLabels.Fleet(state, "rome-fleet-2"));
        Assert.Equal("Fleet-1", UnitLabels.Fleet(state, "carthage-fleet-1"));
    }

    [Fact]
    public void A_new_entity_is_numbered_next_and_the_next_ids_are_simple_numbers()
    {
        var state = State(
            new[] { Army("rome-army-1", "rome"), Army("rome-army-2", "rome") },
            new[] { Fleet("rome-fleet-1", "rome"), Fleet("rome-fleet-2", "rome") });

        Assert.Equal("army-1", UnitLabels.NextArmyId(state));
        Assert.Equal("fleet-1", UnitLabels.NextFleetId(state));
        Assert.Equal("Army-3", UnitLabels.Army(state, "army-1", "rome"));
        Assert.Equal("Fleet-3", UnitLabels.Fleet(state, "fleet-1", "rome"));

        var withOne = state with
        {
            Armies = ValueList.From(state.Armies.Append(Army("army-1", "rome"))),
            Fleets = ValueList.From(state.Fleets.Append(Fleet("fleet-1", "rome"))),
        };
        Assert.Equal("army-2", UnitLabels.NextArmyId(withOne));
        Assert.Equal("fleet-2", UnitLabels.NextFleetId(withOne));
        Assert.Equal("Army-3", UnitLabels.Army(withOne, "army-1"));
        Assert.Equal("Fleet-3", UnitLabels.Fleet(withOne, "fleet-1"));
        Assert.DoesNotContain("split", UnitLabels.NextArmyId(withOne), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("split", UnitLabels.NextFleetId(withOne), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_unknown_id_falls_back_to_its_trailing_number_or_the_id()
    {
        var state = State(Array.Empty<ArmyState>(), Array.Empty<FleetState>());
        Assert.Equal("Fleet-4", UnitLabels.Fleet(state, "north-fleet-4"));
        Assert.Equal("Army old", UnitLabels.Army(state, "old"));
    }
}
