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

    [Fact]
    public void Focus_can_win_a_weaker_attack_and_can_also_defend()
    {
        var match = new TacticalArena.Match("development", 220702, "mixed", "archer", 75);
        var game = TacticalArena.Prepare(match);
        Assert.Equal("defender", TacticalArena.PlayInstant(match, game).Outcome);
        var result = TacticalArena.PlayTactical(match, game, new FocusGeneral(), new ComputerGeneral(), 400);
        Assert.Equal("attacker", result.Outcome);
        Assert.Equal(result, TacticalArena.PlayTactical(match, game, new FocusGeneral(), new ComputerGeneral(), 400));
        Assert.NotEqual("watchdog", TacticalArena.PlayTactical(match, game, new ComputerGeneral(), new FocusGeneral(), 400).Outcome);
    }

    [Fact]
    public void Tactical_strike_odds_follow_the_development_sample()
    {
        Assert.Equal(0, Strategist.FocusOdds(0.25));
        Assert.Equal(6.0 / 64, Strategist.FocusOdds(0.75));
        Assert.Equal(28.0 / 64, Strategist.FocusOdds(1));
        Assert.Equal(42.0 / 64, Strategist.FocusOdds(1.25));
        Assert.Equal(1, Strategist.FocusOdds(3));
    }
}
