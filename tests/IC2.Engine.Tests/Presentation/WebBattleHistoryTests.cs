using IC2.Engine.Battle.Tactical;
using IC2.Engine.Presentation;
using IC2.Web;
using Xunit;
using ModelTestPaths = IC2.Engine.Tests.Model.TestPaths;

namespace IC2.Engine.Tests.Presentation;

public sealed class WebBattleHistoryTests
{
    [Fact]
    public void The_general_finishes_a_battle_with_the_same_ordered_exchanges_as_the_native_report()
    {
        var toy = TacticalSessionTestbed.Toy;
        var session = new GameSession(toy.World, toy.Ruleset, toy.Scenario) { HumanBattles = HumanBattleMode.Tactical };
        var history = new WebBattleHistory();
        string Nation(string id) => session.State.NationById(id)!.Name;
        var orders = File.ReadAllLines(Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "cli", "tactical-battle.txt"));
        SessionOutput? terminal = null;
        foreach (var order in orders.TakeWhile(order => order != "news"))
        {
            terminal = session.Submit(order);
            history.Apply(terminal, Nation);
        }

        Assert.Null(terminal!.OpenBattleView);
        var result = Assert.IsType<TacticalBattleReport>(terminal.EndedBattleReport);
        Assert.Equal(756, result.CapturedMoney);
        Assert.Equal(185, result.CapturedSupplyTons);
        Assert.Equal(result.ExchangeLog.Count, history.ResultEntries.Count);
        Assert.StartsWith("Gallic Bowmen shoots at 1st Guards Battalion.", history.ResultEntries[0]);
        Assert.Contains(history.ResultEntries, line => line.StartsWith("2nd Foot Battalion attacks 1st Guards Battalion."));
        Assert.Contains(history.Entries, line => line == "Computer general for Northern League turned on.");
    }

    [Fact]
    public void Undo_discards_the_provisional_surrender_and_does_not_repeat_frames()
    {
        var session = TacticalSessionTestbed.ToySession(HumanBattleMode.Tactical);
        session.TacticalUndoEnabled = true;
        var history = new WebBattleHistory();
        string Nation(string id) => session.State.NationById(id)!.Name;
        history.Apply(session.Submit("attack-army north-army-1 south-army-1"), Nation);
        var surrender = session.BattleSurrender(true);
        history.Apply(surrender, Nation);
        Assert.Equal("Northern League surrendered.", Assert.Single(history.ResultEntries));
        var count = history.Entries.Count;
        history.Apply(surrender, Nation);
        Assert.Equal(count, history.Entries.Count);

        var undo = session.BattleUndo();
        Assert.True(undo.TacticalRewound);
        history.Apply(undo, Nation);
        Assert.Empty(history.ResultEntries);
        Assert.Empty(history.Entries);
    }
}
