using IC2.Experiments;
using IC2.Host.Observation;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class FocusPlanningTests
{
    private static ForceView Force(int morale) => new("army", "id", "rome", 1, 1, 10,
        [new UnitView("heavy_infantry", 4000, 5, null, false), new UnitView("archers", 2000, 6, null, false)],
        morale, 4200, null);

    [Fact]
    public void Forecast_matches_independent_fit_with_bonus_only_on_enemy()
    {
        var force = Force(60);
        var attack = FocusForecast.Estimate(force, force, true);
        var defence = FocusForecast.Estimate(force, force, false);
        Assert.Equal(0.52645249, attack.Win, 7);
        Assert.Equal(0.20909191, attack.OwnRetained, 7);
        Assert.Equal(0.20012006, attack.EnemyRetained, 7);
        Assert.Equal(0.48264419, defence.Win, 7);
        Assert.True(FocusForecast.Estimate(Force(63), force, true).Win > attack.Win);
        Assert.True(FocusForecast.Estimate(force, Force(63), true).Win < attack.Win);
        Assert.Equal(attack, FocusForecast.Estimate(force with { FieldStrength = 1 }, force, true));
        Assert.InRange(attack.OwnRetained, 0, attack.Win);
        Assert.InRange(attack.EnemyRetained, 0, attack.DestructionRisk);
    }

    [Fact]
    public void Focus_v3_uses_its_own_fit_for_attacks_and_counterattacks()
    {
        var force = Force(60);
        var attack = FocusForecast.Estimate(force, force, true, focusV3: true);
        var defence = FocusForecast.Estimate(force, force, false, focusV3: true);
        Assert.Equal(0.59238269, attack.Win, 7);
        Assert.Equal(0.28473694, attack.OwnRetained, 7);
        Assert.Equal(0.13168020, attack.EnemyRetained, 7);
        Assert.Equal(0.57574840, defence.Win, 7);
        Assert.Equal(0.02033459, defence.DefenceAfterWin(new FocusForecast(0.8, 0.4, 0.1)), 7);
    }

    [Fact]
    public void Preserve_a_last_army_unless_the_threat_is_urgent()
    {
        var fight = new FocusForecast(0.8, 0.35, 0.1);
        Assert.True(fight.CanAttack(false, false));
        Assert.False(fight.CanAttack(false, true));
        Assert.True(fight.CanAttack(true, true));
        Assert.False(new FocusForecast(0.95, 0.1, 0.02).CanAttack(false, false));
    }

    [Fact]
    public void Counterattack_uses_survivors_conditional_on_the_first_win()
    {
        var defence = new FocusForecast(0.9, 0.6, 0.05);
        Assert.Equal(defence.Win, defence.DefenceAfterWin(new FocusForecast(0.7, 0.7, 0.1)), 8);
        Assert.InRange(defence.DefenceAfterWin(new FocusForecast(0.7, 0.35, 0.1)), 0.1, 0.2);
        Assert.Equal(0, defence.DefenceAfterWin(new FocusForecast(0, 0, 1)));
    }

    [Theory]
    [InlineData("instant")]
    [InlineData("computer-generals")]
    [InlineData("tactical")]
    public void Require_Focus_v2(string battles)
    {
        foreach (var player in new[] { "strategist-v3", "strategist-v4" })
            Assert.Equal(2, Cli.Main(["run", "--player", player, "--battles", battles, "--out", "unused"]));
    }

    [Fact]
    public void Capital_expeditions_count_only_the_units_that_fit_and_truncate_before_morale()
    {
        var archers = new UnitView("archers", 3500, 6, null, false);
        var infantry = new UnitView("heavy_infantry", 6000, 6, null, false);
        // Archers get priority. 13 battalions leave room for the small unit only.
        UnitView[] army = [infantry, .. Enumerable.Repeat(archers, 13), infantry with { Troops = 4100 }];
        Assert.Equal((13 * 3500 * 3 + 4100) / 80 * 65, Strategist.LandingStrength(army, 65));
        Assert.Equal(0, Strategist.LandingStrength([], 65));
    }

    [Theory]
    [InlineData("strategist", "3-focus-v2")]
    [InlineData("strategist-v3", "3-focus-v2")]
    [InlineData("strategist-v4", "4-focus-v2")]
    [InlineData("strategist-v2", "2-focus-v2")]
    public void Human_seat_focus_v2_game_has_board_orders_and_replays(string player, string version)
    {
        var root = Directory.CreateTempSubdirectory("ic2-v3-").FullName;
        try
        {
            var folder = Path.Combine(root, "run");
            var trace = Path.Combine(root, "trace");
            Assert.Equal(0, Cli.Main(["run", "--out", folder, "--player", player, "--seat", "rome",
                "--seed", "291", "--rounds", "4", "--battles", "focus-v2", "--trace", trace]));
            var run = Json.Read<Manifest>(File.ReadAllText(Path.Combine(folder, "manifest.json")));
            Assert.Equal(version, run.Player.Version);
            Assert.Equal("external", run.Setup.Controller);
            Assert.Contains(File.ReadLines(trace), line => line.StartsWith("field ", StringComparison.Ordinal));
            Assert.Contains(File.ReadLines(Path.Combine(folder, "journal.jsonl")),
                line => line.Contains("\"verb\":\"battle\"", StringComparison.Ordinal));
            Assert.Equal(0, Cli.Main(["verify", folder]));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
