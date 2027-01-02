using IC2.Engine.Model;
using IC2.Engine.Core;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class ObserverStrategistTests
{
    [Fact]
    public void Macedonia_checkpoint_replays_the_same_orders_and_state_across_rounds()
    {
        var opening = Runner.Resolve("classical-mediterranean");
        var trial = new CampaignTrial("macedonia", 60182, new("Macedonia"), new("map", "player", false, "legacy"));
        var uninterrupted = trial.CreateObserver(opening);
        uninterrupted.ObserverShowcaseId = "macedonia";

        void CompareAfterRound(int from, int to)
        {
            while (uninterrupted.State.Calendar.TurnIndex < from)
            {
                var before = uninterrupted.State;
                uninterrupted.Submit("observer-step");
                Assert.NotSame(before, uninterrupted.State);
            }

            Assert.True(uninterrupted.TryBuildSaveGame(out var checkpoint, out var refusal), refusal);
            var json = SaveManager.Serialize(checkpoint!);
            var save = SaveManager.Load("macedonia.json", json, opening.World, opening.Ruleset);
            Assert.Throws<MalformedGameDataException>(() => new GameSession(opening.World, opening.Ruleset, opening.Scenario, save));
            var resumed = ObserverStrategist.Resume(new ResolvedSave(save, opening.World, opening.Ruleset, opening.Scenario));
            Assert.True(resumed.IsObserverMode);
            Assert.Equal("macedonia", resumed.ObserverStrategistNationId);
            Assert.Equal("macedonia", resumed.ObserverShowcaseId);
            Assert.True(resumed.ObserverTacticalBattles);
            Assert.True(resumed.LegacyMapPeace);
            Assert.Equal(ComputerBattleMode.Map, resumed.ComputerBattles);
            Assert.Equal(GameStateHash.Compute(uninterrupted.State), GameStateHash.Compute(resumed.State));

            while (uninterrupted.State.Calendar.TurnIndex < to)
            {
                var before = uninterrupted.State;
                var expected = uninterrupted.Submit("observer-step");
                var actual = resumed.Submit("observer-step");
                Assert.NotSame(before, uninterrupted.State);
                Assert.Equal(expected.Lines, actual.Lines);
                Assert.Equal(GameStateHash.Compute(uninterrupted.State), GameStateHash.Compute(resumed.State));
            }
        }

        CompareAfterRound(40, 80);
        CompareAfterRound(160, 165);
    }

    [Fact]
    public void Live_planning_follows_the_selected_battle_mode()
    {
        var resolved = Runner.Resolve("classical-mediterranean");
        var session = new GameSession(resolved.World, resolved.Ruleset, resolved.Scenario);
        Assert.False(ObserverStrategist.UsesV3(session));
        session.ObserverTacticalBattles = true;
        session.ComputerBattles = ComputerBattleMode.Formula;
        Assert.True(ObserverStrategist.UsesV3(session));
        session.StrategistImprovedGeneral = false;
        Assert.False(ObserverStrategist.UsesV3(session));
        session.StrategistImprovedGeneral = true;
        Assert.IsType<IC2.Engine.Battle.Tactical.General.FocusV3>(session.StrategistTacticalPolicy);
        session.StrategistTacticalPolicy = null;
        Assert.True(ObserverStrategist.UsesV3(session));
    }

    [Theory]
    [InlineData(ArmyPreservation.Standard)]
    [InlineData(ArmyPreservation.Conservative)]
    [InlineData(ArmyPreservation.Guarded)]
    public void A_second_observer_can_replay_the_orders_without_running_the_strategy(ArmyPreservation preservation)
    {
        var resolved = Runner.Resolve("classical-mediterranean");
        var scenario = resolved.Scenario with
        {
            Seats = ValueList.From(resolved.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        GameSession Create() => new(resolved.World, resolved.Ruleset, scenario, seedOverride: 58101)
        {
            ObserverTacticalBattles = true,
            StrategistTacticalPolicy = preservation != ArmyPreservation.Standard ? new IC2.Engine.Battle.Tactical.General.FocusV3() : null,
        };
        var original = Create();
        var replay = Create();
        var nation = original.State.ActiveNationId;
        var commands = new List<string>();
        ObserverStrategist.Attach(original, nation, reinforcements: preservation == ArmyPreservation.Standard,
            recordOrder: commands.Add, preservation: preservation);
        replay.SetObserverStrategist(nation, submit =>
        {
            foreach (var line in commands) submit(line);
        });

        var turn = original.Submit("observer-step");
        Assert.NotEmpty(commands);
        Assert.Equal(turn.Lines, replay.Submit("observer-step").Lines);
        Assert.Equal(IC2.Engine.Core.GameStateHash.Compute(original.State), IC2.Engine.Core.GameStateHash.Compute(replay.State));
    }

    [Fact]
    public void The_selected_strategist_plays_an_observer_turn_and_manual_orders_stay_disabled()
    {
        var resolved = Runner.Resolve("classical-mediterranean");
        var scenario = resolved.Scenario with
        {
            Seats = ValueList.From(resolved.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        var session = new GameSession(resolved.World, resolved.Ruleset, scenario, seedOverride: 2002);
        ObserverStrategist.Attach(session, "macedonia");
        Assert.Throws<InvalidOperationException>(() => ObserverStrategist.Attach(session, "rome"));
        Assert.True(session.IsObserverMode);
        Assert.Equal("macedonia", Assert.Single(session.State.Nations, n => n.Control == SeatControl.Human).Id);

        for (var i = 0; session.State.ActiveNationId != "macedonia" && i < scenario.Seats.Count; i++)
            session.Submit("observer-step");
        Assert.Equal("macedonia", session.State.ActiveNationId);
        var before = session.State;
        session.Submit("set-tax 0");
        Assert.Same(before, session.State);

        var playerTurn = session.Submit("observer-step");
        Assert.Contains(playerTurn.Lines, line => line.StartsWith("Advanced computer player: Macedonia", StringComparison.Ordinal));
        Assert.Contains(playerTurn.Lines, line => line.StartsWith("> set-tax ", StringComparison.Ordinal));
        Assert.NotEqual("macedonia", session.State.ActiveNationId);
        Assert.True(session.IsObserverMode);
        Assert.False(session.ObserverTacticalBattles);
    }
}
