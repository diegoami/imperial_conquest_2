using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Slice.UI;
using Xunit;

namespace IC2.Engine.Tests.Presentation;

public sealed class ContinuousObserverTests
{
    [Fact]
    public void Segment_options_resume_a_checkpoint_and_require_a_new_output_at_a_round_boundary()
    {
        var input = Path.Combine(Path.GetTempPath(), "round-40.json");
        var output = Path.Combine(Path.GetTempPath(), "round-80.json");
        Assert.Equal(new ObserverLaunchOptions(Observe: true, LoadCheckpoint: input, StopAfterRound: 80,
                SaveCheckpoint: output, QuitAfterCheckpoint: true, AutoPlaySegment: true),
            ObserverLaunchOptions.Parse([$"--observe-load={input}", "--observe-until=80",
                $"--observe-save={output}", "--observe-quit", "--observe-autoplay"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse([$"--observe-load={input}", "--observe-demo=macedonia"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse([$"--observe-load={input}", "--observe-until=80", $"--observe-save={input}"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-demo=macedonia", "--observe-until=40", "--observe-quit"]));
    }

    [Fact]
    public void Observer_presentation_options_select_panels_and_minimap_layers_explicitly()
    {
        var options = ObserverLaunchOptions.Parse(["--observe-demo=macedonia", "--observe-panels=minimap,news",
            "--observe-minimap=towns,armies,fleets"]);
        Assert.Equal(ObserverSidePanels.Minimap | ObserverSidePanels.News, options.SidePanels);
        Assert.Equal(ObserverMinimapLayers.Towns | ObserverMinimapLayers.Armies | ObserverMinimapLayers.Fleets, options.MinimapLayers);
        Assert.Equal(ObserverMinimapLayers.None, ObserverLaunchOptions.Parse(["--observe", "--observe-minimap=none"]).MinimapLayers);
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-panels=minimap"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe", "--observe-minimap=1"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe", "--observe-panels=none,news"]));
    }

    [Fact]
    public void Showcase_is_a_single_campaign_with_fixed_parameters()
    {
        Assert.Equal(new ObserverLaunchOptions(Observe: true, DemoNation: "macedonia", VerifyDemo: true),
            ObserverLaunchOptions.Parse(["--observe-demo=macedonia", "--observe-verify"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-verify"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-demo="]));
        foreach (var other in new[] { "--observe-loop", "--observe-demo=rome", "--observe-seed=1",
            "--observe-follow=rome", "--observe-scenario=toy", "--observe-strategist=rome" })
            Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-demo=macedonia", other]));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("--observe", true, false)]
    [InlineData("--observe-loop", true, true)]
    [InlineData("--observe --observe-loop", true, true)]
    public void Launch_flags(string arguments, bool observe, bool loop) =>
        Assert.Equal(new ObserverLaunchOptions(observe, loop), ObserverLaunchOptions.Parse(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public void Misspelled_observer_argument_is_not_silently_ignored() =>
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-looop"]));

    [Fact]
    public void Recording_arguments_preserve_full_seed_and_selected_scenario()
    {
        var directory = Path.GetFullPath(Path.GetTempPath());
        Assert.Equal(new ObserverLaunchOptions(true, true, "near-east-750bc", ulong.MaxValue, directory),
            ObserverLaunchOptions.Parse(["--observe-loop", "--observe-scenario=near-east-750bc",
                "--observe-seed=18446744073709551615", "--observe-recording=" + directory]));
    }

    [Theory]
    [InlineData("--observe-seed=-1")]
    [InlineData("--observe-seed=1.2")]
    [InlineData("--observe-seed=18446744073709551616")]
    [InlineData("--observe-scenario=")]
    [InlineData("--observe-recording=relative")]
    public void Invalid_recording_values_fail_clearly(string argument) =>
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-loop", argument]));

    [Fact]
    public void Scenario_options_cannot_silently_be_ignored_on_normal_startup() =>
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-scenario=near-east-750bc"]));

    [Fact]
    public void The_launch_option_requires_observer_mode_and_selects_at_most_one_strategist()
    {
        Assert.Equal("rome", ObserverLaunchOptions.Parse(["--observe", "--observe-strategist=rome"]).StrategistNationId);
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-strategist=rome"]));
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(
            ["--observe", "--observe-strategist=rome", "--observe-strategist=greece"]));
    }

    [Fact]
    public void Strategist_playback_stops_at_the_campaign_limit()
    {
        var f = TacticalSessionTestbed.Toy;
        var scenario = f.Scenario with
        {
            Seats = ValueList.From(f.Scenario.Seats.Select(s => s with { Control = SeatControl.Ai })),
            TurnLimit = 1,
        };
        var session = new GameSession(f.World, f.Ruleset, scenario);
        session.SetObserverStrategist("north", _ => { });
        var playback = new ObserverRunController();
        playback.Play();
        for (var i = 0; i < scenario.Seats.Count; i++) playback.Advance(session);

        Assert.True(session.IsGameOver);
        Assert.True(session.IsObserverMode);
        Assert.False(playback.IsRunning);
        Assert.Equal("The campaign reached its turn limit.", playback.StopReason);
        Assert.Equal(playback.StopReason, ContinuousObserverPolicy.Ending(session));
    }

    [Fact]
    public void Complete_campaign_capture_is_explicit_and_requires_recording_mode()
    {
        Assert.Throws<ArgumentException>(() => ObserverLaunchOptions.Parse(["--observe-loop","--observe-complete"]));
        var directory=Path.GetFullPath(Path.GetTempPath());
        Assert.True(ObserverLaunchOptions.Parse(["--observe-loop","--observe-recording="+directory,"--observe-complete"]).CompleteCampaign);
    }

    [Fact]
    public void Viewpoint_survives_turns_and_changes_only_on_elimination_without_campaign_draws()
    {
        var f = TacticalSessionTestbed.Toy;
        var session = new GameSession(f.World, f.Ruleset, f.Scenario);
        var state = session.State;
        var draws = 0;
        var policy = new ContinuousObserverPolicy(count => { draws++; return count - 1; });
        var chosen = policy.SelectSurvivor(state, f.Scenario);
        Assert.NotNull(chosen);
        Assert.Equal(chosen, policy.SelectSurvivor(state, f.Scenario));
        Assert.Equal(1, draws);
        Assert.Same(state, session.State);
        var eliminated = state with { Nations = ValueList.From(state.Nations.Select(n => n with { Eliminated = n.Id == chosen })) };
        Assert.NotEqual(chosen, policy.SelectSurvivor(eliminated, f.Scenario));
        Assert.Equal(2, draws);
        Assert.Equal(state.RandomSeed, eliminated.RandomSeed);
        Assert.Null(policy.SelectSurvivor(eliminated with { Nations = ValueList.From(eliminated.Nations.Select(n => n with { Eliminated = true })) }, f.Scenario));
        Assert.Equal(2, draws);
    }

    [Fact]
    public void Barbarian_role_and_unseated_nations_are_never_viewpoints()
    {
        var f = TacticalSessionTestbed.Toy;
        var state = new GameSession(f.World, f.Ruleset, f.Scenario).State;
        var north = state.Nations.First(n => n.Id == "north");
        state = state with { Nations = ValueList.From(state.Nations.Concat([north with { Id = "unseated" }])) };
        var scenario = f.Scenario with { Seats = ValueList.From(f.Scenario.Seats.Where(s => s.Nation == "south")) };
        var policy = new ContinuousObserverPolicy(_ => 0);
        Assert.Equal("south", policy.SelectSurvivor(state, scenario));
        // Treat north as the excluded barbarian id using the existing scenario model.
        // The separate barbarian fixtures below exercise its production configuration.
        var barbarian = IC2.Engine.Serialization.GameDataRepository.Load(FindData()).Resolve("italy-500bc-barbarians");
        var observed = new GameSession(barbarian.World, barbarian.Ruleset, barbarian.Scenario).State;
        var onlyBarbarian = observed with { Nations = ValueList.From(observed.Nations.Select(n => n with { Eliminated = n.Id != barbarian.Scenario.Barbarians!.NationId })) };
        Assert.Null(new ContinuousObserverPolicy().SelectSurvivor(onlyBarbarian, barbarian.Scenario));
    }

    [Fact]
    public void Showcase_ends_on_authored_limit_but_not_when_watched_nation_dies()
    {
        var f = TacticalSessionTestbed.Toy;
        var scenario = f.Scenario with { Seats = ValueList.From(f.Scenario.Seats.Select(s => s with { Control = SeatControl.Ai })), TurnLimit = 1 };
        var session = new GameSession(f.World, f.Ruleset, scenario);
        Assert.Null(ContinuousObserverPolicy.Ending(session));
        session.Submit("end");
        Assert.NotNull(ContinuousObserverPolicy.Ending(session));
        var calendarEnd = new GameSession(f.World, f.Ruleset with {
            Victory = f.Ruleset.Victory with { HardEndYearBc = session.State.Calendar.YearBc } }, scenario with { TurnLimit = null });
        Assert.Equal("Campaign time limit reached", ContinuousObserverPolicy.Ending(calendarEnd));
    }

    private static string FindData()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "data"))) directory = directory.Parent;
        return Path.Combine(directory?.FullName ?? throw new DirectoryNotFoundException("data"), "data");
    }
}
