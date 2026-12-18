using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Core;
using Xunit;
using ModelTestPaths = IC2.Engine.Tests.Model.TestPaths;

namespace IC2.Engine.Tests.Presentation;

public sealed class InMemoryCheckpointTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ic2-t310-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string PathFor(string name) => Path.Combine(_directory, name);

    private static string ClassicalFile => Path.Combine(ModelTestPaths.DataRoot, "rulesets", "classical-faithful.json");

    [Fact]
    public void The_in_memory_checkpoint_is_what_the_save_verb_writes()
    {
        var session = new GameSession(CoreTestbed.Toy.World, CoreTestbed.Toy.Ruleset, CoreTestbed.Toy.Scenario);
        session.Submit("move north-army-1 4 2");
        var path = PathFor("mid-turn.json");
        Assert.Equal($"Saved to '{path}'.", session.Submit($"save {path}").Lines[1]);

        Assert.True(session.TryBuildSaveGame(out var save, out var refusal));
        Assert.Null(refusal);
        Assert.Equal(File.ReadAllText(path), SaveManager.Serialize(save!));
    }

    [Fact]
    public void A_pending_peace_treaty_offer_refuses_the_checkpoint_with_the_verbs_sentence()
    {
        var session = OfferFixture();
        session.Submit("attack-army north-army-1 south-army-1");
        Assert.True(session.HasPendingPeaceOffers);

        Assert.False(session.TryBuildSaveGame(out var save, out var refusal));
        Assert.Null(save);
        Assert.Equal("Answer the pending peace treaty offer (peace-yes / peace-no) before saving.", refusal);

        var path = PathFor("pending-offer.json");
        Assert.Equal(refusal, session.Submit($"save {path}").Lines[1]);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_suspended_ai_turn_refuses_the_checkpoint_with_the_verbs_sentence()
    {
        var session = TacticalSessionTestbed.ToySession(
            HumanBattleMode.Tactical, armies: TacticalSessionTestbed.WeakAttacker());
        session.Submit("declare-war south");
        Assert.NotNull(session.Submit("end").OpenBattleView);

        Assert.False(session.TryBuildSaveGame(out var save, out var refusal));
        Assert.Null(save);
        Assert.Equal("Finish the battle first: the turn is in progress.", refusal);

        var path = PathFor("suspended.json");
        Assert.Equal(refusal, session.Submit($"save {path}").Lines[1]);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_battle_between_half_rounds_refuses_the_checkpoint_and_its_start_allows_it()
    {
        var classical = GameDataLoader.LoadFile<Ruleset>(ClassicalFile);
        var ruleset = classical with
        {
            Combat = classical.Combat with
            {
                Tactical = classical.Combat.Tactical with { MidBattleSave = "halfRoundStart" },
            },
        };
        var session = TacticalSessionTestbed.ToySession(
            HumanBattleMode.Tactical, ruleset, TacticalSessionTestbed.StrongAttacker());
        Assert.NotNull(session.Submit("attack-army north-army-1 south-army-1").OpenBattleView);

        Assert.True(session.TryBuildSaveGame(out var atStart, out var none));
        Assert.Null(none);
        Assert.NotNull(atStart!.Battle);

        var path = PathFor("half-round-start.json");
        Assert.Equal($"Saved to '{path}'.", session.Submit($"save {path}").Lines[1]);
        Assert.Equal(File.ReadAllText(path), SaveManager.Serialize(atStart));

        session.Submit("battle place 1 1 2");

        Assert.False(session.TryBuildSaveGame(out var midBattle, out var refusal));
        Assert.Null(midBattle);
        Assert.Equal("Save at the start of a half-round, before giving any battle order.", refusal);

        var existing = PathFor("mid-battle.json");
        File.WriteAllText(existing, "existing file");
        Assert.Equal(refusal, session.Submit($"save {existing}").Lines[1]);
        Assert.Equal("existing file", File.ReadAllText(existing));
    }

    [Fact]
    public void A_refused_checkpoint_leaves_the_session_unchanged_and_allows_one_once_the_offer_is_answered()
    {
        var session = OfferFixture();
        session.Submit("attack-army north-army-1 south-army-1");
        var before = session.State;

        Assert.False(session.TryBuildSaveGame(out _, out _));
        Assert.Equal(before, session.State);

        session.Submit("peace-no");
        var declined = session.LastOrderResult;
        Assert.True(declined?.IsAccepted == true);
        Assert.Equal("diplomacy.decline-peace-treaty", declined!.CommandKind);
        Assert.Empty(declined.Events);
        Assert.True(session.TryBuildSaveGame(out var save, out var refusal));
        Assert.Null(refusal);
        Assert.Equal(session.State, save!.State);
    }

    private static GameSession OfferFixture()
    {
        var toy = CoreTestbed.Toy;
        var customRuleset = toy.Ruleset with
        {
            Combat = toy.Ruleset.Combat with
            {
                AutoPeaceChanceNumerator = toy.Ruleset.Combat.AutoPeaceChanceDenominator,
                AutoPeaceLoserUnityThreshold = -1,
                AutoPeaceLoserCityThreshold = 0,
            },
        };

        var reserve = new StartingArmy(
            "north-reserve", "north", X: 2, Y: 1, Morale: 1, Money: 0, SupplyTons: 0, Moves: 5,
            Units: ValueList.Of(new UnitSlot(MercenaryLabel: 0, "heavy_infantry", Troops: 480000, Quality: 5, Name: "Reserve")));

        var southArmy = toy.World.StartingArmies.Single(a => a.Id == "south-army-1") with { X = 4, Y = 2 };
        var customWorld = toy.World with
        {
            StartingArmies = ValueList.From(
                toy.World.StartingArmies.Select(a => a.Id == "south-army-1" ? southArmy : a).Append(reserve)),
        };

        return new GameSession(customWorld, customRuleset, toy.Scenario);
    }
}
