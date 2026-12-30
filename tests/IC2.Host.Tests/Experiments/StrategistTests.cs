using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

/// <summary>#2188: the programmed player plays any nation, twice the same, and its record replays.</summary>
public sealed class StrategistTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ic2-strategist-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(0, 3, true, 0)]   // Peace, even after losses.
    [InlineData(2, 1, false, 0)]  // Do not block the first army.
    [InlineData(1, 0, true, 200)]
    [InlineData(1, 2, true, 400)]
    [InlineData(4, 6, true, 600)] // At most three average cities.
    public void Recruitment_reserve_uses_the_larger_of_wars_and_recent_losses(
        int enemies, int losses, bool hasArmy, int expected)
    {
        Assert.Equal(expected, Strategist.CityLossReserve(4000, 20, enemies, losses, hasArmy));
    }

    [Fact]
    public void Small_nations_keep_at_least_three_quarters_of_their_borrowing_target()
    {
        Assert.Equal(250, Strategist.CityLossReserve(1000, 4, 3, 1, true));
    }

    [Theory]
    [InlineData(4000, 26, 2, 218, 89)]   // Rome can afford the order with 194 left.
    [InlineData(2960, 18, 1, 46, 118)]   // Macedonia still cannot with 67 left.
    [InlineData(1920, 11, 1, -17, 174)]  // The ordinary budget already allows for deficits.
    [InlineData(4000, 26, 2, 500, 0)]    // A surplus cannot increase the original budget.
    public void Only_positive_quarterly_income_offsets_the_extra_reserve(
        int target, int cities, int enemies, int income, int expected)
    {
        Assert.Equal(expected, Strategist.CityLossReserve(target, cities, enemies, 0, true, income));
    }

    [Theory]
    // At war, but neither a shrinking limit after losses nor a deficit against a dominant rival.
    [InlineData(-3000, 4000, 4000, 0, 50, 20, 45, false)]
    [InlineData(-3000, 4000, 4000, 0, -50, 20, 39, false)]
    [InlineData(-3000, 4000, 4000, 0, -50, 20, 40, true)]
    [InlineData(-2000, 4000, 4300, 1, 50, 20, 10, true)]
    [InlineData(-1999, 4000, 4300, 1, -50, 20, 50, false)]
    [InlineData(-3000, 4000, 4300, 0, 50, 20, 10, false)]
    [InlineData(-3000, 4000, 4000, 1, 50, 20, 10, false)]
    [InlineData(-3000, 4000, 4300, 1, -50, 20, 0, false)]
    public void Pressure_requires_financial_exposure_and_a_current_threat(
        int money, int limit, int peak, int losses, int net, int cities, int enemy, bool expected)
    {
        Assert.Equal(expected, Strategist.UnderRecruitmentPressure(money, limit, peak, losses, net, cities, enemy));
    }

    [Fact]
    public void Guard_reproduces_the_labs_recruiter_escapes_and_siege_decisions()
    {
        // Lab #6, Guard arm. Two recruiter escapes and 22 siege vetoes in 58 rounds.
        var log = Path.Combine(_root, "guard.jsonl");
        Assert.Equal(0, Cli.Main(["observe-strategist", "--seat", "macedonia", "--seed", "770287591",
            "--information", "player", "--battles", "focus-v3", "--computer-battles", "formula",
            "--repeat-turn", "on", "--out", log]));
        using var result = System.Text.Json.JsonDocument.Parse(File.ReadLines(log).Last());
        Assert.Equal(298, result.RootElement.GetProperty("orders").GetInt32());
        Assert.Equal("8a8a611c3ae49d20c1ce67d05489a763cae8f61e8f1c865893d9502726f19489",
            result.RootElement.GetProperty("finalStateHash").GetString());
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
