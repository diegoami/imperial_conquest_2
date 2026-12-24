using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

/// <summary>#2188: the programmed player plays any nation, twice the same, and its record replays.</summary>
public sealed class StrategistTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ic2-strategist-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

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
        Assert.True(result.OrdersAccepted > 4 * result.OrdersRefused, $"{result.OrdersAccepted} orders, {result.OrdersRefused} refused");
        Assert.False(result.RefusalsByCode.ContainsKey("invalid_arguments"));
    }

    [Fact]
    public void A_setting_is_changed_by_name_and_an_unknown_one_is_refused()
    {
        var settings = new StrategistSettings().With("HoldUnity=700,AttackRatio=1.5,WeakWait=false");
        Assert.Equal((700, 1.5, false), (settings.HoldUnity, settings.AttackRatio, settings.WeakWait));
        Assert.Contains("HoldUnity = 700", new Strategist(settings).Info.Settings, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => settings.With("Nothing=1"));
    }
}
