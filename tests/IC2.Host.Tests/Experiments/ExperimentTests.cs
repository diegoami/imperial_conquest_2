using System.Text.Json;
using IC2.Engine.Ai;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Experiments;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Experiments;

/// <summary>#2186: a recorded campaign replays, an altered one does not, and the score is the engine's.</summary>
public sealed class ExperimentTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ic2-experiments-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Human_seat_delegates_both_attack_and_defence_and_replays_the_orders()
    {
        var run = Path.Combine(_root, "human-seat");
        Assert.Equal(0, Cli.Main(["run", "--out", run, "--player", "strategist", "--seat", "greece",
            "--seed", "277", "--rounds", "24", "--battles", Runner.HumanSeatGeneral]));
        var manifest = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json")));
        Assert.Equal("2", manifest.Player.Version);
        Assert.Equal(Runner.HumanSeatGeneral, manifest.Setup.Battles);
        var orders = File.ReadLines(Path.Combine(run, "journal.jsonl"))
            .Select(line => Json.Read<IC2.Host.Persistence.JournalEntry>(line))
            .Where(entry => entry.Line == "battle general on").ToArray();
        Assert.Contains(orders, order => order.Lines!.Contains("Computer general is on for the defender."));
        Assert.Contains(orders, order => order.Lines!.Contains("Computer general is on for the attacker."));
        Assert.All(orders, order => Assert.True(order.Accepted));
        Assert.Equal(0, Cli.Main(["verify", run]));
    }

    [Fact]
    public void A_production_run_is_the_engines_own_game_and_a_changed_record_is_found()
    {
        var run = Path.Combine(_root, "production");
        string[] arguments = ["run", "--out", run, "--scenario", "toy-3city", "--seat", "south", "--seed", "7", "--rounds", "12"];
        Assert.Equal(0, Cli.Main(arguments));
        Assert.Equal(2, Cli.Main(arguments));
        Assert.Equal(0, Cli.Main(["verify", run]));
        Assert.Equal(2, Cli.Main(["verify", run, "--alter", "1"]));

        var manifest = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json")));
        var toy = Repository.Resolve("toy-3city");
        var seats = toy.Scenario with { Seats = ValueList.From(toy.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })) };
        var direct = AiGameRunner.Run(toy.World, toy.Ruleset, seats, 7, manifest.Result!.NationTurns);
        Assert.Equal(GameStateHash.Compute(direct.FinalState), manifest.Result.FinalStateHash);
        Assert.Equal(0, direct.CommandsRejected);
        Assert.Equal(manifest.Result.Rounds + 1, File.ReadAllLines(Path.Combine(run, "rounds.jsonl")).Length);

        // A row changed by hand is caught by the file's hash; with the hash changed too, by the replay.
        var rows = Path.Combine(run, "rounds.jsonl");
        File.WriteAllText(rows, File.ReadAllText(rows).Replace("\"round\":3,\"nationTurns\":6", "\"round\":3,\"nationTurns\":7", StringComparison.Ordinal));
        Assert.Equal(1, Cli.Main(["verify", run]));
        manifest.Files!["rounds.jsonl"] = Identity.Sha(rows);
        File.WriteAllText(Path.Combine(run, "manifest.json"), Json.Indented(manifest));
        Assert.Contains("DIVERGED at round 3:", Output(["verify", run], 1), StringComparison.Ordinal);
    }

    [Fact]
    public void Verification_reports_the_calendar_round_when_the_seat_falls_mid_lap()
    {
        var run = Path.Combine(_root, "partial-lap");
        Assert.Equal(0, Cli.Main(["run", "--out", run, "--player", "pass", "--seat", "galatia",
            "--seed", "2004", "--rounds", "20"]));
        var result = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json"))).Result!;
        Assert.Equal("seat-lost", result.Outcome);
        var last = File.ReadLines(Path.Combine(run, "rounds.jsonl")).TakeLast(2)
            .Select(line => Json.Read<RoundRow>(line)).ToArray();
        Assert.Equal(last[0].Round, last[1].Round);
        Assert.True(last[1].NationTurns > last[0].NationTurns);
        Assert.Contains($"{last[1].Round} rounds, {last[1].NationTurns} nation turns", Output(["verify", run], 0), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("map", "off")]
    [InlineData("formula", "on")]
    public void Replay_reads_computer_rules_from_the_manifest(string mode, string repeat)
    {
        var run = Path.Combine(_root, "computer-rules");
        Assert.Equal(0, Cli.Main(["run", "--out", run, "--player", "pass", "--scenario", "toy-3city",
            "--seat", "north", "--rounds", "2", "--computer-battles", mode, "--repeat-turn", repeat]));
        var setup = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json"))).Setup;
        Assert.Equal(mode, setup.ComputerBattles);
        Assert.Equal(repeat == "on", setup.RepeatTurn);
        Assert.Equal(0, Cli.Main(["verify", run]));
        Assert.Equal(2, Cli.Main(["verify", run, "--computer-battles", "formula"]));
    }

    [Fact]
    public void A_players_run_replays_and_an_altered_order_is_found_where_it_was_given()
    {
        Players.All["test-tax"] = () => new TaxPlayer(failInRound: null);
        var run = Path.Combine(_root, "tax");
        Assert.Equal(0, Cli.Main(["run", "--out", run, "--player", "test-tax", "--scenario", "toy-3city", "--seat", "north", "--rounds", "6"]));
        Assert.Contains("6 rounds", Output(["verify", run], 0), StringComparison.Ordinal);
        Assert.Contains("DIVERGED at seq 3 ", Output(["verify", run, "--alter", "3"], 1), StringComparison.Ordinal);

        var result = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json"))).Result!;
        var playback = Path.Combine(_root, "playback.html");
        Assert.Equal(0, Cli.Main(["verify", run, "--visual-out", playback]));
        var html = File.ReadAllText(playback);
        const string dataTag = """<script type="application/json" id="replay-data">""";
        var start = html.IndexOf(dataTag, StringComparison.Ordinal) + dataTag.Length;
        using var recording = JsonDocument.Parse(html[start..html.IndexOf("</script>", start, StringComparison.Ordinal)]);
        var frames = recording.RootElement.GetProperty("frames");
        Assert.Equal("set-tax 11", frames[1].GetProperty("line").GetString());
        Assert.Equal(result.FinalStateHash, frames[frames.GetArrayLength() - 1].GetProperty("stateHash").GetString());
        var notWritten = Path.Combine(_root, "altered.html");
        Assert.Equal(2, Cli.Main(["verify", run, "--alter", "3", "--visual-out", notWritten]));
        Assert.False(File.Exists(notWritten));

        Assert.Equal((12, 6), (result.OrdersAccepted, result.OrdersRefused));
        Assert.Equal(6, result.RefusalsByCode["verb_not_allowed"]);
        Assert.Contains("controller of the seat", Output(["compare", run, ProductionRun()], 0), StringComparison.Ordinal);
        Assert.DoesNotContain("seat-token", File.ReadAllText(Path.Combine(run, "journal.jsonl")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_that_fails_keeps_what_it_had()
    {
        Players.All["test-broken"] = () => new TaxPlayer(failInRound: 3);
        var run = Path.Combine(_root, "broken");
        Assert.Equal(3, Cli.Main(["run", "--out", run, "--player", "test-broken", "--scenario", "toy-3city", "--seat", "north", "--rounds", "6"]));
        var manifest = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json")));
        Assert.StartsWith("failed after round 3", manifest.Status, StringComparison.Ordinal);
        Assert.Null(manifest.Result);
        Assert.Equal(4, File.ReadAllLines(Path.Combine(run, "rounds.jsonl")).Length);
        Assert.True(File.Exists(Path.Combine(run, "journal.jsonl")));
        Assert.Equal(1, Cli.Main(["verify", run]));
        Assert.Contains("failed after round 3", Output(["compare", run], 0), StringComparison.Ordinal);
    }

    [Fact]
    public void The_pilot_becomes_a_record_with_the_figures_of_its_report_and_an_altered_order_diverges()
    {
        var run = Path.Combine(_root, "pilot");
        Assert.Equal(0, Cli.Main(["adopt", Path.Combine(RepositoryRoot, "artifacts", "mcp", "t2184"), "--out", run, "--player", "session", "--version", "t2184"]));
        var result = Json.Read<Manifest>(File.ReadAllText(Path.Combine(run, "manifest.json"))).Result!;
        Assert.Equal(("incomplete", 20, 320), (result.Outcome, result.Rounds, result.NationTurns));
        Assert.Equal((61, 71, 149, 24), (result.CitiesAtStart, result.CitiesAtEnd, result.OrdersAccepted, result.OrdersRefused));
        Assert.Equal(new IC2.Experiments.Battles(7, 2, 8, 5, 0, 0), result.Battles);
        Assert.Contains("DIVERGED at seq 86 (round 8, move)", Output(["verify", run, "--alter", "86"], 1), StringComparison.Ordinal);
    }

    [Fact]
    public void Each_ending_is_told_apart_and_a_win_needs_every_city()
    {
        var toy = Repository.Resolve("toy-3city");
        var opening = GameStateFactory.CreateInitial(toy.World, toy.Ruleset, toy.Scenario);
        GameState Owned(params string[] owners) => opening with
        {
            Cities = ValueList.From(opening.Cities.Select((city, index) => city with { Owner = owners[index] })),
        };
        GameState Without(GameState state, string nation) => state with
        {
            Nations = ValueList.From(state.Nations.Select(n => n.Id == nation ? n with { Eliminated = true } : n)),
        };
        GameState Last(GameState state) => state with { Calendar = state.Calendar with { YearBc = toy.Ruleset.Victory.HardEndYearBc } };
        string Outcome(params GameState[] states) => Score(false, states);
        string Score(bool external, params GameState[] states)
        {
            var ledger = new Ledger("north", opening, toy.Ruleset, toy.Scenario, external);
            foreach (var state in states)
            {
                ledger.Step(state, [], 1);
                ledger.EndRound();
            }

            return ledger.Finish("test").Outcome;
        }

        Assert.Equal("won", Outcome(Without(Owned("north", "north", "north"), "south")));
        Assert.Equal("incomplete", Outcome(Without(Owned("north", "north", "south"), "south")));
        Assert.Equal("seat-lost", Outcome(Without(Owned("south", "south", "south"), "north")));
        Assert.Equal("other-won", Outcome(Owned("south", "south", "south")));
        Assert.Equal("expired", Outcome(Last(Owned("north", "north", "south"))));
        Assert.Equal("stalled", Outcome(opening));

        // Deposed: the nation keeps its cities and the AI plays it on.
        var deposed = Owned("north", "south", "south");
        deposed = deposed with
        {
            Nations = ValueList.From(deposed.Nations.Select(n => n.Id == "north" ? n with { Control = SeatControl.Ai } : n)),
        };
        Assert.Equal("seat-lost", Score(true, deposed));
        Assert.Equal("incomplete", Score(false, deposed));
        Assert.Equal("expired", Score(true, Last(deposed)));
        Assert.Equal("incomplete", Outcome(Owned("north", "south", "south")));
    }

    private string ProductionRun()
    {
        var run = Path.Combine(_root, "reference");
        Assert.Equal(0, Cli.Main(["run", "--out", run, "--scenario", "toy-3city", "--seat", "north", "--rounds", "6"]));
        return run;
    }

    private static string Output(string[] arguments, int code)
    {
        var console = Console.Out;
        using var text = new StringWriter();
        Console.SetOut(text);
        try
        {
            Assert.Equal(code, Cli.Main(arguments));
        }
        finally
        {
            Console.SetOut(console);
        }

        return text.ToString();
    }

    private sealed class TaxPlayer(int? failInRound) : IPlayer
    {
        private int _round;

        public PlayerInfo Info { get; } = new("test-tax", "1", "");

        public void Turn(IC2.Experiments.Seat seat)
        {
            if (_round++ == failInRound)
            {
                throw new InvalidOperationException("the player broke");
            }

            Assert.Equal(seat.NationId, seat.Reads.Status(seat.Token).ActiveNationId);
            Assert.True(seat.Order("set-tax", Args(("rate", 10 + _round))).Accepted);
            Assert.False(seat.Order("no-such-verb").Accepted);
        }
    }
}
