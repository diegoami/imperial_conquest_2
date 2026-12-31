using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

/// <summary>#2188: the programmed player plays any nation, twice the same, and its record replays.</summary>
public sealed class StrategistTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ic2-strategist-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Guard_funds_mercenaries_after_marching_between_paydays()
    {
        // Lab #6 ended this opening in round 58. With town payments it diverges before then.
        var game = Runner.Resolve("classical-mediterranean");
        var scenario = game.Scenario with
        {
            Seats = ValueList.From(game.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        var session = new GameSession(game.World, game.Ruleset, scenario, seedOverride: 770287591)
        {
            ObserverTacticalBattles = true,
            ComputerBattles = ComputerBattleMode.Formula,
            RepeatInterruptedTurn = true,
            StrategistTacticalPolicy = new IC2.Engine.Battle.Tactical.General.FocusV3(playerReports: true),
        };
        var orders = new List<string>();
        ObserverStrategist.Attach(session, "macedonia", recordOrder: orders.Add, playerReports: true);
        for (var i = 0; i < 58 * scenario.Seats.Count && session.State.Calendar.TurnIndex < 58; i++)
        {
            var state = session.State;
            orders.Clear();
            session.Submit("observer-step");
            if (state.Calendar.TurnIndex == 6 && state.ActiveNationId == "macedonia")
            {
                Assert.Contains("move army-8 152 39", orders);
                Assert.Equal("transfer-money army-8 335", orders.Last());
            }
        }
        Assert.Equal(58, session.State.Calendar.TurnIndex);
        Assert.Equal("0004a7629899a0023519ccf7ae71b190abcc31a8aea23e4b965d07c420c8ee70",
            IC2.Engine.Core.GameStateHash.Compute(session.State));
    }

    [Fact]
    public void Early_pay_only_fills_the_gap_and_respects_purse_and_credit_limits()
    {
        var regular = new IC2.Host.Observation.UnitView("heavy_infantry", 6000, 5, null, false);
        var hired = regular with { Mercenary = true };
        Assert.Equal(0, Strategist.MercenaryTopUp([regular], 0, 500));
        Assert.Equal(50, Strategist.MercenaryTopUp([regular, hired], 30, 500));
        Assert.Equal(0, Strategist.MercenaryTopUp([hired], 80, 500));
        Assert.Equal(25, Strategist.MercenaryTopUp([hired], 0, 25));
        Assert.Equal(0, Strategist.MercenaryTopUp([hired], 0, -10));
        Assert.Equal(10, Strategist.MercenaryTopUp(Enumerable.Repeat(hired, 20).ToArray(), 990, 500));
    }

    [Theory]
    [InlineData("rome")]
    [InlineData("dacia")]
    public void It_grows_plays_the_same_game_twice_and_replays(string nation)
    {
        string Play(string name)
        {
            var folder = Path.Combine(_root, name);
            Assert.Equal(0, Cli.Main(["run", "--out", folder, "--player", "strategist", "--seat", nation, "--seed", "7", "--rounds", "14", "--trace", folder + ".log"]));
            return folder;
        }

        var first = Play("first");
        var again = Play("again");
        Assert.Equal(File.ReadAllText(Path.Combine(first, "rounds.jsonl")), File.ReadAllText(Path.Combine(again, "rounds.jsonl")));
        Assert.Equal(File.ReadAllText(first + ".log"), File.ReadAllText(again + ".log"));
        Assert.Equal(0, Cli.Main(["verify", first]));

        var result = Json.Read<Manifest>(File.ReadAllText(Path.Combine(first, "manifest.json"))).Result!;
        Assert.True(result.CitiesAtEnd >= result.CitiesAtStart, $"{result.CitiesAtStart} to {result.CitiesAtEnd}");
        Assert.True(result.OrdersAccepted > result.OrdersRefused, $"{result.OrdersAccepted} orders, {result.OrdersRefused} refused");
        Assert.False(result.RefusalsByCode.ContainsKey("invalid_arguments"));
    }

    [Fact]
    public void A_setting_is_changed_by_name_and_an_unknown_one_is_refused()
    {
        var settings = new StrategistSettings().With("HoldUnity=700,AttackRatio=1.5");
        Assert.Equal((700, 1.5), (settings.HoldUnity, settings.AttackRatio));
        Assert.Contains("HoldUnity = 700", new Strategist(settings).Info.Settings, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => settings.With("Nothing=1"));
    }

    [Theory]
    [InlineData("tactical", "270")]
    [InlineData("focus-v2", "280")]
    public void Tactical_attacks_and_interrupted_defences_replay_as_complete_rounds(string mode, string seed)
    {
        var folder = Path.Combine(_root, "focus");
        Assert.Equal(0, Cli.Main(["run", "--out", folder, "--player", "strategist", "--seat", "rome",
            "--seed", seed, "--rounds", "18", "--battles", mode]));
        var run = Json.Read<Manifest>(File.ReadAllText(Path.Combine(folder, "manifest.json")));
        Assert.Equal(mode, run.Setup.Battles);
        var journal = File.ReadLines(Path.Combine(folder, "journal.jsonl"))
            .Select(Json.Read<IC2.Host.Persistence.JournalEntry>).ToArray();
        Assert.Contains(journal, e => e.Verb == "attack-army" && e.BattleOpen == true);
        Assert.Contains(journal, e => e.Verb == "end" && e.BattleOpen == true);
        Assert.DoesNotContain(journal, e => e.Verb == "battle" && e.Accepted == false);
        var battles = run.Result!.Battles;
        Assert.Equal(journal.Count(e => e.BattleReport != null), battles.FieldWon + battles.FieldLost);
        Assert.Equal(19, File.ReadLines(Path.Combine(folder, "rounds.jsonl")).Count());
        Assert.Equal(0, Cli.Main(["verify", folder]));
    }
}
