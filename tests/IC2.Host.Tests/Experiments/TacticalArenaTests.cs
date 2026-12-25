using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Presentation;
using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class TacticalArenaTests
{
    [Fact]
    public void The_baseline_matches_the_production_session_and_a_watchdog_does_not_award_a_win()
    {
        var match = new TacticalArena.Match("development", 220701, "mixed", "mixed", 100);
        var game = TacticalArena.Prepare(match);
        var ruleset = Runner.Resolve("classical-mediterranean").Ruleset;
        var attacker = game.Armies[0];
        var defender = game.Armies[1];

        var session = TacticalBattleSession.Open(game, attacker.Id, defender.Id, ruleset,
            out var opened, captureTimeline: false, automaticHalfRoundLimit: 400);
        var expected = session.Conclude(opened, ruleset);
        Assert.NotNull(expected.State);
        Assert.NotNull(expected.Report);

        var actual = TacticalArena.PlayTactical(match, game, new ComputerGeneral(), new ComputerGeneral(), 400);
        Assert.Equal(expected.Report.WinnerArmyId == attacker.Id ? "attacker" : "defender", actual.Outcome);
        Assert.Equal(attacker.TotalTroops - (expected.State.ArmyById(attacker.Id)?.TotalTroops ?? 0), actual.AttackerLost);
        Assert.Equal(defender.TotalTroops - (expected.State.ArmyById(defender.Id)?.TotalTroops ?? 0), actual.DefenderLost);
        Assert.Equal(actual, TacticalArena.PlayTactical(match, game, new ComputerGeneral(), new ComputerGeneral(), 400));

        var instant = TacticalArena.PlayInstant(match, game);
        Assert.Equal(actual.Conditions, instant.Conditions);
        Assert.Equal((4200, 4200), (instant.Conditions.AttackerPower, instant.Conditions.DefenderPower));
        Assert.Equal("defender", instant.Outcome);

        var stopped = TacticalArena.PlayTactical(match, game, NullTacticalGeneral.Instance, NullTacticalGeneral.Instance, 3);
        Assert.Equal("watchdog", stopped.Outcome);
        Assert.Equal(3, stopped.HalfRounds);
        Assert.Null(stopped.AttackerLost);
        Assert.Null(stopped.DefenderLost);
        Assert.Null(stopped.FinalStateHash);
    }
}
