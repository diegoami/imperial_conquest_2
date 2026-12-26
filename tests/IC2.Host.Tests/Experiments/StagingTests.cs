using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class StagingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Lone_stack_waits_for_recruits_only_out_of_danger(bool danger)
    {
        var game = Runner.Resolve("classical-mediterranean");
        var world = game.World with
        {
            Terrain = new(TerrainEncoding.RunLength, ValueList.Of(new TerrainRun(2, game.World.Width * game.World.Height))),
        };
        var scenario = game.Scenario with
        {
            Seats = ValueList.From(game.Scenario.Seats.Select(s => s with { Control = SeatControl.Ai })),
        };
        var start = new GameSession(world, game.Ruleset, scenario, seedOverride: 42).State;
        const string me = "greece";
        Assert.Equal(me, start.ActiveNationId);
        var city = start.CityById(start.NationById(me)!.CapitalCityId!)!;
        var slot = new RecruitmentSlot(city.Id, "heavy_infantry", 6000, 10);
        var weak = new ArmyState("waiting", me, city.X, city.Y + 1, 8, 60, 0, 20, null, null,
            ValueList.Of(new UnitSlot(0, "light_infantry", 1000, 4, "Guard")));
        var foe = weak with
        {
            Id = "enemy", Nation = "rome", X = weak.X + 11,
            Units = ValueList.From(Enumerable.Range(0, 10).Select(i => new UnitSlot(i, "heavy_infantry", 6000, 8, "Veterans"))),
        };
        var state = start with
        {
            Armies = danger ? ValueList.Of(weak, foe) : ValueList.Of(weak),
            Fleets = ValueList<FleetState>.Empty,
            Relations = start.Relations.WithRelation(me, "rome", game.Ruleset.Diplomacy.StateCodes.War),
            Nations = ValueList.From(start.Nations.Select(n => n.Id != me ? n : n with
            {
                RecruitmentSlots = ValueList.From(Enumerable.Repeat(slot, 4)),
            })),
        };
        var session = new GameSession(world, game.Ruleset, scenario,
            new SaveGame(state.SchemaVersion, "test", "test", state.ScenarioId, state.WorldId, state.RulesetId, state))
            { ObserverTacticalBattles = true };
        var seen = new List<StagingDecision>();
        ObserverStrategist.Attach(session, me, observeStaging: seen.Add);
        session.Submit("observer-step");
        var decision = Assert.Single(seen);
        Assert.Equal(danger, decision.Danger);
        var after = session.State.ArmyById(weak.Id)!;
        if (danger)
            Assert.True(Geography.Distance(after.X, after.Y, foe.X, foe.Y) > 11);
        else
            Assert.Equal((weak.X, weak.Y), (after.X, after.Y));
    }
}
