using IC2.Engine.Presentation;
using Xunit;
using ModelTestPaths = IC2.Engine.Tests.Model.TestPaths;

namespace IC2.Engine.Tests.Presentation;

public sealed class BattleOrderOutcomeTests
{
    private static GameSession OpenBattle()
    {
        var session = TacticalSessionTestbed.ToySession(HumanBattleMode.Tactical);
        session.Submit("move north-army-1 4 3");
        var output = session.Submit("attack-army north-army-1 south-army-1");
        Assert.Contains(output.Lines, line => line.Contains("the battle opens on the board", StringComparison.Ordinal));
        return session;
    }

    [Fact]
    public void An_attack_that_opens_the_board_leaves_no_typed_order_outcome()
    {
        var session = OpenBattle();

        Assert.Null(session.LastOrderResult);
        Assert.Null(session.LastBattleOrderResult);
    }

    [Fact]
    public void Battle_orders_leave_their_typed_outcome()
    {
        var session = OpenBattle();

        session.Submit("battle show");
        Assert.Null(session.LastBattleOrderResult);

        session.Submit("battle move 20 8 8");
        var refused = session.LastBattleOrderResult;
        Assert.NotNull(refused);
        Assert.False(refused!.Accepted);

        var placed = session.Submit("battle place 1 1 2");
        var accepted = session.LastBattleOrderResult;
        Assert.NotNull(accepted);
        Assert.True(accepted!.Accepted);
        Assert.Equal(accepted.Lines, placed.Lines.Skip(1).Take(accepted.Lines.Count).ToArray());
        Assert.Null(session.LastOrderResult);

        session.Submit("status");
        Assert.Null(session.LastBattleOrderResult);

        session.Submit("battle surrender");
        Assert.Null(session.LastBattleOrderResult);

        session.Submit("battle undo");
        Assert.Null(session.LastBattleOrderResult);

        session.Submit("battle accept");
        Assert.Null(session.LastBattleOrderResult);
    }

    [Fact]
    public void Every_battle_order_of_the_fixture_script_leaves_a_typed_acceptance_and_keeps_the_golden()
    {
        var toy = TacticalSessionTestbed.Toy;
        var session = new GameSession(toy.World, toy.Ruleset, toy.Scenario, seedOverride: null, humanSeatNationId: null)
        {
            HumanBattles = HumanBattleMode.Tactical,
        };
        var transcript = new System.Text.StringBuilder();
        var orders = 0;

        foreach (var line in File.ReadAllLines(Path.Combine(
            ModelTestPaths.RepositoryRoot, "tests", "fixtures", "cli", "tactical-battle.txt")))
        {
            var output = session.Submit(line);
            foreach (var text in output.Lines)
            {
                transcript.Append(text).Append('\n');
            }

            var isOrder = line.StartsWith("battle ", StringComparison.Ordinal) && line != "battle show";
            if (isOrder)
            {
                orders++;
                Assert.True(session.LastBattleOrderResult?.Accepted == true, line);
                var typed = session.LastBattleOrderResult!;
                Assert.Equal(typed.Lines, output.Lines.Skip(1).Take(typed.Lines.Count).ToArray());
            }
            else
            {
                Assert.Null(session.LastBattleOrderResult);
            }

            if (output.ShouldExit)
            {
                break;
            }
        }

        Assert.Equal(13, orders);
        Assert.Equal(
            File.ReadAllText(Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "cli", "tactical-battle.golden.txt")),
            transcript.ToString());
    }
}
