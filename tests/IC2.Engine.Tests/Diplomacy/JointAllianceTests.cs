using IC2.Engine.Battle;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Import;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Model;
using IC2.Engine.Tests.Import;
using Xunit;

namespace IC2.Engine.Tests.Diplomacy;

public sealed class JointAllianceTests
{
    private static readonly ResolvedScenario Classical =
        GameDataRepository.Load(TestPaths.DataRoot).Resolve("classical-mediterranean");

    [Theory]
    [InlineData("dacia-thracia", 2)]
    [InlineData("galatia-bithynia", 2)]
    [InlineData("illyria-greece", 0)]
    public void Prepared_pairs_keep_the_normal_seeded_turn_order(string id, int originalRelation)
    {
        var (scenario, world, rules) = Classical;
        var pair = CampaignPair.Find(id);
        var watch = new GameSession(world, rules, scenario, seedOverride: 73611001);
        var game = new GameSession(world, rules, pair.Playable(scenario), seedOverride: 73611001, pair: pair, jointAlliance: true);

        Assert.Equal(originalRelation, world.StartingRelations!.Get(pair.First, pair.Second));
        Assert.Equal(rules.Diplomacy.StateCodes.Alliance, game.State.Relations.Get(pair.First, pair.Second));
        Assert.Equal(watch.State.TurnOrder, game.State.TurnOrder);
        var order = game.State.TurnOrder.Where(pair.Includes).ToArray();
        Assert.Equal(order[0], game.State.ActiveNationId);
        game.Submit("end");
        Assert.Equal(order[1], game.State.ActiveNationId);
    }

    [Fact]
    public void Opening_wars_and_new_wars_from_other_alliances_are_shared_but_peace_is_separate()
    {
        var (scenario, world, rules) = Classical;
        var pair = CampaignPair.Find("dacia-thracia");
        var codes = rules.Diplomacy.StateCodes;
        world = world with { StartingRelations = world.StartingRelations!.WithRelation("dacia", "rome", codes.War) };
        var game = new GameSession(world, rules, scenario, pair: pair, jointAlliance: true);
        game.SetObserverStrategist("dacia", _ => { });
        game.SetObserverStrategist("thracia", _ => { });
        var state = game.State;

        Assert.Equal(codes.War, state.Relations.Get("thracia", "rome"));
        state = RelationTransitions.BreakToPeace(state, rules, "thracia", "rome");
        Assert.Equal(rules.Diplomacy.CooldownAfterEndedWar, state.Relations.Get("thracia", "rome"));
        Assert.Equal(codes.War, state.Relations.Get("dacia", "rome"));
        state = RelationTransitions.FormAlliance(state, rules, "greece", "rome");
        state = RelationTransitions.DeclareWar(state, rules, "thracia", "greece");
        Assert.Equal(codes.War, state.Relations.Get("dacia", "greece"));

        state = state with { Relations = state.Relations.WithRelation("media", "celtiberia", codes.Alliance) };
        state = RelationTransitions.DeclareWar(state, rules, "dacia", "media");
        Assert.Equal(codes.War, state.Relations.Get("thracia", "celtiberia"));

        state = RelationTransitions.DeclareWar(state, rules, "carthage", "macedonia");
        state = RelationTransitions.FormAlliance(state, rules, "dacia", "macedonia");
        Assert.Equal(codes.War, state.Relations.Get("thracia", "carthage"));

        state = RelationTransitions.DeclareWar(state, rules, "dacia", "thracia");
        state = RelationTransitions.BreakToPeace(state, rules, "dacia", "thracia");
        Assert.Equal(codes.Alliance, state.Relations.Get("dacia", "thracia"));
    }

    [Fact]
    public void Post_battle_peace_leaves_the_joint_partner_at_war()
    {
        var (scenario, world, rules) = Classical;
        var pair = CampaignPair.Find("dacia-thracia");
        var game = new GameSession(world, rules, scenario, pair: pair, jointAlliance: true);
        game.SetObserverStrategist("dacia", _ => { });
        game.SetObserverStrategist("thracia", _ => { });
        var before = RelationTransitions.DeclareWar(game.State, rules, "rome", "dacia");
        var treaty = new PeaceTreatyTriggered("rome", "dacia", LoserUnity: 100, LoserCityCount: 8);
        var after = PeaceTreatySystem.Apply(before, rules, world, treaty, DiplomacyTestbed.Rng());

        Assert.Equal(rules.Diplomacy.CooldownAfterEndedWar, after.Relations.Get("rome", "dacia"));
        Assert.Equal(rules.Diplomacy.StateCodes.War, after.Relations.Get("rome", "thracia"));
        Assert.Equal(rules.Diplomacy.StateCodes.Alliance, after.Relations.Get("dacia", "thracia"));
    }

    [Fact]
    public void Original_save_export_refuses_to_drop_the_joint_rule()
    {
        var (scenario, world, rules) = Classical;
        var pair = CampaignPair.Find("dacia-thracia");
        var game = new GameSession(world, rules, pair.Playable(scenario), pair: pair, jointAlliance: true);
        var exception = Assert.Throws<OriginalSaveExportException>(() => OriginalSaveExporter.ToDocument(game, OriginalSaveExportTests.Ui));

        Assert.Contains(exception.Refusals, refusal => refusal.Field == "jointAlliance"
            && refusal.Code == OriginalSaveExportRefusal.UnsupportedFeature);
    }

    [Fact]
    public void Save_restores_the_pact_and_a_deposed_seat_leaves_the_other_playable()
    {
        var (scenario, world, rules) = Classical;
        var pair = CampaignPair.Find("dacia-thracia");
        var game = new GameSession(world, rules, pair.Playable(scenario), seedOverride: 73611001, pair: pair, jointAlliance: true);
        Assert.True(game.TryBuildSaveGame(out var save, out var refusal), refusal);
        var loaded = SaveManager.Load("test.json", SaveManager.Serialize(save!), world, rules);
        var resumed = new GameSession(world, rules, scenario, loaded);
        Assert.Equal(game.State, resumed.State);
        var active = resumed.State.ActiveNationId;
        var next = pair.First == active ? pair.Second : pair.First;
        Assert.Contains(resumed.Submit($"declare-war {next}").Lines, line => line.Contains("Joint allies cannot"));
        game.Submit("end");
        resumed.Submit("end");
        Assert.Equal(game.State, resumed.State);

        var stressed = save! with { State = save.State with
        {
            Nations = ValueList.From(save.State.Nations.Select(nation => nation.Id == next
                ? nation with { Treasury = -10_000 } : nation)),
        }};
        resumed = new GameSession(world, rules, scenario, stressed);
        Assert.Contains(resumed.Submit("end").SeatFalls, fall => fall.NationId == next && fall.Reason == SeatFallReason.Unpaid);
        Assert.False(resumed.IsGameOver);
        Assert.Equal(active, resumed.State.ActiveNationId);
        Assert.False(CampaignPair.Protects(resumed.State, active, next));
        Assert.Equal(SeatControl.Human, resumed.State.NationById(active)!.Control);
    }
}
