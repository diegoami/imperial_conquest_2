using IC2.Engine.Core;
using IC2.Engine.Economy;
using IC2.Engine.Model;
using IC2.Engine.Naval;
using IC2.Engine.Persistence;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Import;
using Xunit;

namespace IC2.Engine.Tests.Naval;

public sealed class FleetCargoAuditTests
{
    [Fact]
    public void ClassicalCargoIsConsistentAfterEverySeatTurn()
    {
        var world = RealGameData.World;
        var rules = RealGameData.Ruleset;
        var scenario = RealGameData.Scenario;
        var registry = SystemRegistry.FromEngineAssembly();
        var dispatcher = new CommandDispatcher(registry, rules, world, NullEventSink.Instance);
        var coordinator = new TurnCoordinator(registry, rules, world, NullEventSink.Instance, dispatcher, scenario);
        var state = GameStateFactory.CreateInitial(world, rules, scenario) with { RandomSeed = 4018 };
        var sawPassenger = false;
        for (var turn = 0; turn < 320; turn++)
        {
            state = coordinator.RunTurn(state).State;
            CheckCargo(state);
            sawPassenger |= state.Fleets.Any(f => f.IsCarryingArmy);
        }
        Assert.True(sawPassenger);
    }

    internal static void CheckCargo(GameState state)
    {
        var seen = new HashSet<string>();
        foreach (var fleet in state.Fleets)
        {
            if (fleet.CarriedArmyId is not { } id) continue;
            Assert.True(seen.Add(id), $"Duplicate cargo {id}");
            var army = state.ArmyById(id);
            Assert.NotNull(army);
            Assert.Equal(fleet.Id, army.AboardFleetId);
            Assert.Equal(fleet.Nation, army.Nation);
            Assert.Equal((fleet.X, fleet.Y), (army.X, army.Y));
        }
        foreach (var army in state.Armies.Where(a => a.IsEmbarked))
            Assert.Contains(army.Id, seen);
    }

    private static GameState Loaded()
    {
        var state = NavalTestbed.InitialState();
        var army = state.Armies.First(a => a.Nation == "north") with
        {
            X = 0, Y = 3, CoveredTileCode = null, AboardFleetId = "second",
            Money = 0, SupplyTons = 0, Morale = 60,
            Units = ValueList.Of(new UnitSlot(0, "heavy_cavalry", 2000, 6, "Cargo"))
        };
        var other = army with { Id = "other", AboardFleetId = "first" };
        var fleet = new FleetState("second", army.Nation, 0, 3, 5, 40, 68, 0, 1000, null, null, army.Id, null);
        var loaded = state with
        {
            Fleets = ValueList.Of(fleet with { Id = "first", CarriedArmyId = other.Id }, fleet),
            Armies = ValueList.Of(army, other)
        };
        CheckCargo(loaded);
        return loaded;
    }

    [Fact]
    public void NativeSavePreservesTwoLoadedFleetsOnOneSquareAndRejectsMismatchedCargo()
    {
        var state = Loaded();
        var save = new SaveGame(state.SchemaVersion, "cargo", "Cargo", state.ScenarioId,
            state.WorldId, state.RulesetId, state);
        Assert.Equal(state, SaveManager.Load("cargo.json", SaveManager.Serialize(save)).State);

        var second = state.Fleets[1];
        foreach (var invalid in new[] { second with { Nation = "south" }, second with { Y = second.Y + 1 } })
        {
            var broken = save with { State = state with { Fleets = ValueList.Of(state.Fleets[0], invalid) } };
            var error = Assert.Throws<MalformedGameDataException>(() =>
                SaveManager.Load("cargo.json", SaveManager.Serialize(broken)));
            Assert.Contains("fleet 'second'", error.Message);
            Assert.Contains($"army '{second.CarriedArmyId}'", error.Message);
        }
    }

    [Fact]
    public void DesertionClearsOnlySecondCarrier()
    {
        var mercenary = NavalTestbed.InitialState().Armies.SelectMany(a => a.Units).First(u => u.IsMercenary);
        var state = Loaded();
        state = state with { Armies = ValueList.Of(state.Armies[0] with { Units = ValueList.Of(mercenary) }, state.Armies[1]) };
        var after = NavalTestbed.CoordinatorOnly(null, typeof(QuarterlyEconomySystem)).FireQuarterBoundary(state, 0);
        CheckCargo(after);
        Assert.Null(after.ArmyById(state.Armies[0].Id));
        Assert.Null(after.FleetById("second")!.CarriedArmyId);
        Assert.Equal("other", after.FleetById("first")!.CarriedArmyId);
    }

    [Fact]
    public void NoFoodReducesMoraleWithoutDeletingPassengers()
    {
        var state = Loaded();
        var tick = NavalTestbed.CoordinatorOnly(null, typeof(ArmySupplyAndMoraleSystem));
        for (var turn = 0; turn < 30; turn++)
        {
            state = tick.RunRoundTick(state).State;
            CheckCargo(state);
            Assert.Equal(2, state.Armies.Count);
            Assert.All(state.Armies, a => Assert.Equal(2000, a.TotalTroops));
        }
        Assert.All(state.Armies, a => Assert.True(a.Morale < 60));
    }

    [Fact]
    public void StormRemovesOnlySecondPassenger()
    {
        var state = Loaded();
        var tick = NavalTestbed.CoordinatorOnly(null, typeof(FleetTickSystem));
        var after = tick.RunRoundTick(state with { RandomSeed = 8 }).State;
        CheckCargo(after);
        Assert.Equal("other", after.FleetById("first")!.CarriedArmyId);
        Assert.Null(after.FleetById("second")!.CarriedArmyId);
        Assert.Null(after.ArmyById(state.Armies[0].Id));
    }

    [Fact]
    public void MissingPassengerDoesNotCrashFleetTick()
    {
        var state = Loaded();
        state = state with { Armies = ValueList.Of(state.Armies[1]) };
        var tick = NavalTestbed.CoordinatorOnly(null, typeof(FleetTickSystem));
        var after = tick.RunRoundTick(state with { RandomSeed = 8 }).State;
        Assert.Equal("other", after.FleetById("first")!.CarriedArmyId);
        Assert.NotNull(after.ArmyById("other"));
        Assert.NotNull(after.FleetById("second"));
    }

    [Fact]
    public void EmptyFleetStoresCanLeadToLossOfOnlyTheSecondCarrier()
    {
        var state = Loaded();
        var limit = NavalTestbed.Ruleset.Naval.DeathConditionThreshold;
        var second = state.Fleets[1] with { ConditionPercent = limit + 3, SupplyTons = 0 };
        var tick = NavalTestbed.CoordinatorOnly(null, typeof(FleetTickSystem));
        var before = state with { RandomSeed = 38, Fleets = ValueList.Of(state.Fleets[0], second) };
        // Same weather with stores aboard leaves the ship exactly at the survival threshold.
        var supplied = tick.RunRoundTick(before with
        {
            Fleets = ValueList.Of(state.Fleets[0], second with { SupplyTons = 1000 })
        }).State;
        CheckCargo(supplied);
        Assert.Equal(limit, supplied.FleetById("second")!.ConditionPercent);

        var low = tick.RunRoundTick(before).State;
        CheckCargo(low);
        Assert.Equal(limit - 1, low.FleetById("second")!.ConditionPercent);
        Assert.Equal(state.Armies[0].Id, low.FleetById("second")!.CarriedArmyId);

        var after = tick.RunRoundTick(low).State;
        CheckCargo(after);
        Assert.Equal("other", after.FleetById("first")!.CarriedArmyId);
        Assert.Null(after.FleetById("second"));
        Assert.Null(after.ArmyById(second.CarriedArmyId!));
    }
}
