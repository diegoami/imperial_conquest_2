using IC2.Engine.Ai;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using Xunit;

namespace IC2.Engine.Tests.Presentation;

public sealed class ObserverTacticalTests
{
    private static GameSession Build(bool tactical = true, bool capture = true, bool faithful = false)
    {
        var toy = TacticalSessionTestbed.Toy;
        var rules = faithful ? toy.Ruleset with { Flags = toy.Ruleset.Flags with { AiEconomy = AiEconomyModel.Original } } : toy.Ruleset;
        var width = faithful ? 320 : 20; var height = faithful ? 140 : 15;
        var world = toy.World with { Id = faithful ? "classical-mediterranean" : toy.World.Id, Width = width, Height = height,
            Terrain = new(TerrainEncoding.RunLength, ValueList.Of(new TerrainRun(2, width * height))),
            StartingFleets = ValueList<StartingFleet>.Empty,
            StartingArmies = ValueList.Of(
                TacticalSessionTestbed.Army("north-army-1", "north", 3, 3, 68,
                    TacticalSessionTestbed.Unit("heavy_infantry", 20000, 6, "Strong")),
                TacticalSessionTestbed.Army("south-army-1", "south", 4, 3, 60,
                    TacticalSessionTestbed.Unit("light_infantry", 1000, 6, "Weak"))) };
        var scenario = toy.Scenario with { WorldId = world.Id, Seats = ValueList.From(toy.Scenario.Seats.Select(s => s with { Control = SeatControl.Ai })) };
        var initial = new GameSession(world, rules, scenario, seedOverride: 42);
        var state = initial.State with { Relations = initial.State.Relations.WithRelation("north", "south", rules.Diplomacy.StateCodes.War) };
        return new GameSession(world, rules, scenario, new SaveGame(state.SchemaVersion, "observer", "observer",
            state.ScenarioId, state.WorldId, state.RulesetId, state))
        { ObserverTacticalBattles = tactical, CaptureObserverBattle = (_, _) => capture };
    }

    [Theory]
    [InlineData("north", false)]
    [InlineData("south", false)]
    [InlineData("north", true)]
    [InlineData("south", true)]
    public void Strategist_uses_human_opening_on_either_side(string nation, bool focusV3)
    {
        ObserverBattleReplay Fight(bool? improved)
        {
            var session = Build();
            session.ComputerBattles = ComputerBattleMode.Formula;
            session.SetObserverStrategist(nation, submit =>
            {
                if (nation == "north") submit("attack-army north-army-1 south-army-1");
            });
            Assert.IsType<IC2.Engine.Battle.Tactical.General.FocusV3>(session.StrategistTacticalPolicy);
            if (!focusV3) session.StrategistTacticalPolicy = null;
            if (improved.HasValue) session.StrategistImprovedGeneral = improved.Value;
            return Assert.Single(session.Submit("observer-step").ObserverBattles);
        }

        var replay = Fight(null);
        // Match a manual human opening, including unit order, morale and initial moves.
        var manual = TacticalBattleSession.Open(replay.AtAttack, "north-army-1", "south-army-1",
            TacticalSessionTestbed.Toy.Ruleset, out _);
        Assert.Equal(manual.DrainTimeline()[0].After.View.Slots, replay.Frames[0].After.View.Slots);
        var side = nation == "north" ? 0 : 1;
        Assert.All(replay.Frames, f =>
        {
            Assert.False(f.After.View.ComputerControlled[side]);
            Assert.False(f.After.View.ComputerGeneral[side]);
            Assert.True(f.After.View.ComputerControlled[1 - side]);
        });
        Assert.Equal(Fight(true).Frames, replay.Frames);
        Assert.NotEqual(Fight(false).Frames, replay.Frames);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Full_tactical_observation_uses_both_generals_and_continues_one_AI_pass(bool faithful)
    {
        var session = Build(faithful: faithful);
        var events = new List<DomainEvent>();
        session.EventsPublished += events.AddRange;
        var output = session.Submit("observer-step");
        var replay = Assert.Single(output.ObserverBattles);
        Assert.NotEmpty(replay.Frames);
        Assert.All(replay.Frames, frame => Assert.All(frame.After.View.ComputerControlled, Assert.True));
        Assert.Contains(replay.Frames, f => f.Kind == TacticalFrameKind.Terminal);
        Assert.Contains(replay.Frames, f => f.Event is TacticalShotEvent or TacticalMeleeEvent);
        Assert.True(replay.Frames[^1].After.View.IsOver);
        Assert.True(replay.Report.ExchangeLog.Count > 0);
        Assert.Null(session.OpenTacticalBattle);
        Assert.Null(output.OpenBattleView);
        Assert.Equal("south", session.State.ActiveNationId);
        var pass = Assert.Single(events.OfType<AiTurnDecided>(), e => e.NationId == "north");
        Assert.Equal(0, pass.CommandsRejected);
        Assert.Single(output.StrategicTimeline.Steps, s => s.Identity == "observer:" + replay.BattleId);
        Assert.Equal(output.ObserverBattles, session.LastObserverBattles);
    }

    [Fact]
    public void Captured_and_fast_forwarded_tactical_fights_have_identical_state_seed_and_reports()
    {
        var watched = Build(capture: true);
        var unwatched = Build(capture: false);
        var events = new List<DomainEvent>();
        var other = new List<DomainEvent>();
        watched.EventsPublished += events.AddRange; unwatched.EventsPublished += other.AddRange;
        var visible = watched.Submit("observer-step");
        var quick = unwatched.Submit("observer-step");
        Assert.Equal(watched.State, unwatched.State);
        Assert.Equal(events, other);
        Assert.Equal(Assert.Single(visible.ObserverBattles).Report, Assert.Single(quick.ObserverBattles).Report);
        Assert.Empty(quick.ObserverBattles[0].Frames);
        var retained = visible.ObserverBattles;
        watched.Submit("status");
        Assert.Empty(watched.LastObserverBattles);
        Assert.NotEmpty(retained[0].Frames);
    }

    [Fact]
    public void Failed_capture_filter_does_not_change_the_battle_or_random_seed()
    {
        var expected = Build(capture: false); expected.Submit("observer-step");
        var failed = Build(); failed.CaptureObserverBattle = (_, _) => throw new InvalidOperationException("view failure");
        var output = failed.Submit("observer-step");
        Assert.Equal(expected.State, failed.State);
        Assert.Empty(Assert.Single(output.ObserverBattles).Frames);
    }

    [Fact]
    public void Computer_formula_is_the_instant_path_even_when_the_observer_requests_tactical()
    {
        var formula = Build();
        formula.ComputerBattles = ComputerBattleMode.Formula;
        var instant = Build(tactical: false);
        var expected = instant.Submit("observer-step");
        var actual = formula.Submit("observer-step");
        Assert.Empty(actual.ObserverBattles);
        Assert.NotEmpty(actual.Battles);
        Assert.Equal(expected.Lines, actual.Lines);
        Assert.Equal(expected.Battles, actual.Battles);
        Assert.Equal(instant.State, formula.State);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void An_interrupted_computer_restarts_from_the_retained_pass_only_when_requested(bool repeat, int passes)
    {
        var session = Build(faithful: true);
        session.ComputerBattles = ComputerBattleMode.Formula;
        session.RepeatInterruptedTurn = repeat;
        session.SetObserverStrategist("south", _ => { });
        var events = new List<DomainEvent>();
        session.EventsPublished += events.AddRange;
        Assert.Single(session.Submit("observer-step").ObserverBattles);
        Assert.Equal(passes, events.OfType<AiTurnDecided>().Count(e => e.NationId == "north"));
        Assert.Equal("south", session.State.ActiveNationId);
    }

    private sealed class FixedRoll(int roll) : IBattleDraws
    {
        public int Random(int n) => n == 5 ? roll : 0;
    }

    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(1, false, false, true)]
    [InlineData(2, false, false, false)]
    [InlineData(0, true, false, false)]
    [InlineData(0, false, true, false)]
    public void Tactical_computer_peace_applies_immediately_after_a_strict_gate(int roll, bool failUnity, bool failCities, bool peace)
    {
        var session = Build();
        var rules = session.Ruleset with { Combat = session.Ruleset.Combat with
        {
            AutoPeaceChanceDenominator = 5, AutoPeaceChanceNumerator = 2,
            AutoPeaceLoserUnityThreshold = failUnity ? 1000 : 0,
            AutoPeaceLoserCityThreshold = failCities ? session.State.CountCitiesOwnedBy("south") : -1,
        } };
        var fight = TacticalBattleSession.Open(session.State, "north-army-1", "south-army-1", rules,
            out var opened, bothComputerControlled: true);
        var done = fight.Conclude(opened, rules, new FixedRoll(roll), session.World, computerPeace: true);
        Assert.True(done.PeaceDrawn);
        Assert.False(done.PeaceOffered);
        Assert.Equal(peace, done.Events.OfType<IC2.Engine.Diplomacy.AiPeaceTreatyApplied>().Any());
        Assert.Equal(peace, done.State!.Relations.Get("north", "south") != rules.Diplomacy.StateCodes.War);
    }

    [Fact]
    public void Legacy_instant_watch_stays_explicit_and_has_no_tactical_replay()
    {
        var plain = Build(tactical: false);
        var state = plain.State;
        var instant = new GameSession(plain.World, plain.Ruleset, plain.Scenario,
            new SaveGame(state.SchemaVersion, "legacy", "Legacy", state.ScenarioId, state.WorldId, state.RulesetId, state));
        Assert.False(instant.ObserverTacticalBattles);
        var a = plain.Submit("observer-step"); var b = instant.Submit("observer-step");
        Assert.Equal(plain.State, instant.State);
        Assert.Equal(a.Lines, b.Lines);
        Assert.Empty(a.ObserverBattles);
        Assert.NotEmpty(a.Battles);
    }

    [Fact]
    public void Observer_tactical_policy_does_not_replace_normal_human_instant_battles_after_takeover()
    {
        var session = Build();
        session.Submit("take-control north");
        Assert.False(session.IsObserverMode);
        var output = session.Submit("attack-army north-army-1 south-army-1");
        Assert.Empty(output.ObserverBattles);
        Assert.NotEmpty(output.Battles);
        Assert.Null(session.OpenTacticalBattle);
    }

    [Theory]
    [InlineData("north")]
    [InlineData("south")]
    public void Computer_generals_play_both_sides_of_external_seat_battles(string externalSeat)
    {
        var session = Build(tactical: false);
        session.HumanBattles = HumanBattleMode.ComputerGenerals;
        var output = session.Submit($"take-control {externalSeat}");
        if (externalSeat == "north")
            output = session.Submit("attack-army north-army-1 south-army-1");

        var battle = Assert.Single(output.ObserverBattles);
        Assert.NotEmpty(battle.Frames);
        Assert.All(battle.Frames, frame => Assert.All(frame.After.View.ComputerControlled, Assert.True));
        Assert.Contains(battle.Frames, frame => frame.Event is TacticalShotEvent or TacticalMeleeEvent);
        Assert.Null(session.OpenTacticalBattle);
        Assert.Equal(SeatControl.Human, session.State.NationById(externalSeat)!.Control);
    }

    [Theory]
    [InlineData("north", true)]
    [InlineData("south", true)]
    [InlineData("north", false)]
    public void The_strategist_obeys_the_observer_battle_preference(string strategist, bool tactical)
    {
        var session = Build(tactical: tactical);
        session.SetObserverStrategist(strategist, submit =>
            Assert.True(submit("attack-army north-army-1 south-army-1").Command!.IsAccepted));

        var output = session.Submit("observer-step");

        Assert.True(session.IsObserverMode);
        Assert.Null(session.OpenTacticalBattle);
        if (tactical)
        {
            var battle = Assert.Single(output.ObserverBattles);
            Assert.NotEmpty(battle.Frames);
            Assert.All(battle.Frames, frame => Assert.False(frame.After.View.ComputerControlled[strategist == "north" ? 0 : 1]));
            Assert.Contains(battle.Frames, frame => frame.Event is TacticalShotEvent or TacticalMeleeEvent);
        }
        else
        {
            Assert.Empty(output.ObserverBattles);
            Assert.NotEmpty(output.Battles);
        }
    }

    [Fact]
    public void Automation_budget_aborts_without_advancing_the_seat_or_applying_partial_battles()
    {
        var session = Build();
        session.ObserverAutomaticHalfRoundLimit = 1;
        var before = session.State;
        Assert.Throws<TacticalAutomationLimitException>(() => session.Submit("observer-step"));
        Assert.Equal(before, session.State);
        Assert.Empty(session.LastObserverBattles);
        Assert.Equal(StrategicTravelBatch.Empty, session.LastStrategicTimeline);
        session.ObserverAutomaticHalfRoundLimit = 1000;
        session.Submit("observer-step");
        var fresh = Build(); fresh.Submit("observer-step");
        Assert.Equal(fresh.State, session.State); // Retrying cannot reroll a failed computation.
    }
}
