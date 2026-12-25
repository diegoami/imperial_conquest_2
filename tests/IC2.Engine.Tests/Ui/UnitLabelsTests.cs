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
    public void Duplicate_army_and_fleet_numbers_across_nations_are_qualified_by_nation_name()
    {
        var state = State(
            new[] { Army("north-army-1", "north"), Army("south-army-1", "south"), Army("north-army-2", "north") },
            new[] { Fleet("north-fleet-1", "north"), Fleet("south-fleet-1", "south"), Fleet("north-fleet-2", "north") });
        var north = state.NationById("north")!.Name;
        var south = state.NationById("south")!.Name;

        Assert.Equal($"{north} Army-1", UnitLabels.Army(state, "north-army-1"));
        Assert.Equal("Army-2", UnitLabels.Army(state, "north-army-2"));
        Assert.Equal($"{south} Army-1", UnitLabels.Army(state, "south-army-1"));
        Assert.Equal($"{north} Fleet-1", UnitLabels.Fleet(state, "north-fleet-1"));
        Assert.Equal("Fleet-2", UnitLabels.Fleet(state, "north-fleet-2"));
        Assert.Equal($"{south} Fleet-1", UnitLabels.Fleet(state, "south-fleet-1"));
    }

    [Fact]
    public void Non_numbered_ids_use_the_nation_name_or_the_stripped_prefix()
    {
        var state = State(
            new[] { Army("army-north", "north") },
            new[] { Fleet("fleet-south", "south"), Fleet("fleet-etruria", "south") });
        var north = state.NationById("north")!.Name;
        var south = state.NationById("south")!.Name;

        Assert.Equal($"Army of {north}", UnitLabels.Army(state, "army-north"));
        Assert.Equal($"Fleet of {south}", UnitLabels.Fleet(state, "fleet-south"));
        Assert.Equal("Fleet etruria", UnitLabels.Fleet(state, "fleet-etruria"));
    }

    [Fact]
    public void A_new_entity_is_numbered_next_and_the_next_ids_are_simple_numbers()
    {
        var state = State(
            new[] { Army("rome-army-1", "rome"), Army("rome-army-2", "rome") },
            new[] { Fleet("rome-fleet-1", "rome"), Fleet("rome-fleet-2", "rome") });

        Assert.Equal("army-3", UnitLabels.NextArmyId(state));
        Assert.Equal("fleet-3", UnitLabels.NextFleetId(state));
        Assert.Equal("Army-3", UnitLabels.Army(state, "army-3", "rome"));
        Assert.Equal("Fleet-3", UnitLabels.Fleet(state, "fleet-3", "rome"));

        var withOne = state with
        {
            Armies = ValueList.From(state.Armies.Append(Army("army-3", "rome"))),
            Fleets = ValueList.From(state.Fleets.Append(Fleet("fleet-3", "rome"))),
        };
        Assert.Equal("army-4", UnitLabels.NextArmyId(withOne));
        Assert.Equal("fleet-4", UnitLabels.NextFleetId(withOne));
        Assert.Equal("Army-3", UnitLabels.Army(withOne, "army-3"));
        Assert.Equal("Fleet-3", UnitLabels.Fleet(withOne, "fleet-3"));
        Assert.DoesNotContain("split", UnitLabels.NextArmyId(withOne), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("split", UnitLabels.NextFleetId(withOne), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Original_world_ids_are_zero_based_and_labels_stay_stable_when_another_entity_is_removed()
    {
        var state = State(
            new[] { Army("army-0", "rome"), Army("army-1", "rome"), Army("army-2", "carthage") },
            new[] { Fleet("fleet-0", "carthage") }) with { WorldId = "classical-mediterranean" };

        Assert.Equal("Army-1", UnitLabels.Army(state, "army-0"));
        Assert.Equal("Army-2", UnitLabels.Army(state, "army-1"));
        Assert.Equal("Army-3", UnitLabels.Army(state, "army-2"));
        Assert.Equal("Fleet-1", UnitLabels.Fleet(state, "fleet-0"));
        Assert.Equal("fleet-1", UnitLabels.NextFleetId(state));

        var afterRemoval = state with
        {
            Armies = ValueList.From(state.Armies.Where(a => a.Id != "army-0")),
        };
        Assert.Equal("Army-2", UnitLabels.Army(afterRemoval, "army-1"));
        Assert.Equal("Army-3", UnitLabels.Army(afterRemoval, "army-2"));
        Assert.Equal("army-3", UnitLabels.NextArmyId(afterRemoval));
        Assert.Equal("Army-4", UnitLabels.Army(afterRemoval, "army-3", "rome"));
    }

    [Fact]
    public void Engine_messages_can_replace_raw_ids_with_labels()
    {
        var state = State(
            new[] { Army("army-0", "rome"), Army("army-1", "rome") },
            new[] { Fleet("fleet-0", "rome") }) with { WorldId = "classical-mediterranean" };

        Assert.Equal("Fleet 'Fleet-1' has only 3 ships; Army-2 cannot move.",
            UnitLabels.Readable(state, "Fleet 'fleet-0' has only 3 ships; army-1 cannot move."));
    }

    [Fact]
    public void An_unknown_id_falls_back_to_its_trailing_number_or_the_id()
    {
        var state = State(Array.Empty<ArmyState>(), Array.Empty<FleetState>());
        Assert.Equal("Fleet-4", UnitLabels.Fleet(state, "north-fleet-4"));
        Assert.Equal("Army old", UnitLabels.Army(state, "old"));
    }
}
