using System.Text.RegularExpressions;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Core;
using Xunit;
using ModelTestPaths = IC2.Engine.Tests.Model.TestPaths;

namespace IC2.Engine.Tests.Presentation;

public sealed class TypedOrderOutcomeTests
{
    private static readonly Dictionary<string, string> RefusingLines = new(StringComparer.Ordinal)
    {
        ["army-transfer"] = "army-transfer north-army-1 south-army-1",
        ["disband-army"] = "disband-army south-army-1",
        ["disband-unit"] = "disband-unit north-army-1 9",
        ["join-armies"] = "join-armies north-army-1 south-army-1",
        ["join-units"] = "join-units north-army-1 0 1",
        ["rename-unit"] = "rename-unit south-army-1 0 Name",
        ["split-army"] = "split-army north-army-1 north-army-9 99",
        ["split-unit"] = "split-unit north-army-1 0 999999",
        ["attack-army"] = "attack-army north-army-1 north-army-1",
        ["attack-fleet"] = "attack-fleet north-fleet-1 north-fleet-1",
        ["besiege-city"] = "besiege-city north-army-1 arx",
        ["order-city"] = "order-city meridia fortify 1",
        ["accept-offer"] = "accept-offer",
        ["decline-offer"] = "decline-offer",
        ["declare-war"] = "declare-war north",
        ["make-peace"] = "make-peace south",
        ["propose-alliance"] = "propose-alliance north",
        ["propose-trade"] = "propose-trade north",
        ["buy"] = "buy north-army-1 meridia 50",
        ["set-tax"] = "set-tax 500",
        ["transfer-money"] = "transfer-money south-army-1 10",
        ["move"] = "move south-army-1 0 0",
        ["buy-fleet-supply"] = "buy-fleet-supply north-fleet-1 portus 5",
        ["disembark-army"] = "disembark-army north-army-1",
        ["embark-army"] = "embark-army north-army-1 north-fleet-1",
        ["fleet-transfer"] = "fleet-transfer north-fleet-1 north-fleet-2 1 1 1",
        ["join-fleets"] = "join-fleets north-fleet-1 south-fleet-1",
        ["move-fleet"] = "move-fleet north-fleet-1 999 999",
        ["order-fleet"] = "order-fleet portus 10 north-fleet-2",
        ["repair-fleet"] = "repair-fleet north-fleet-1 5",
        ["scuttle-fleet"] = "scuttle-fleet south-fleet-1",
        ["split-fleet"] = "split-fleet north-fleet-1 north-fleet-9 99",
        ["hire-mercenary"] = "hire-mercenary north-army-1 0",
        ["mobilize"] = "mobilize 0 north-recruit-army",
        ["recruit-standing"] = "recruit-standing arx heavy_infantry 99999999",
        ["disband-slot"] = "disband-slot 99",
    };

    private static GameSession NewToySession() =>
        new(CoreTestbed.Toy.World, CoreTestbed.Toy.Ruleset, CoreTestbed.Toy.Scenario);

    [Fact]
    public void Every_order_verb_refused_by_the_engine_leaves_a_matching_typed_rejection()
    {
        var expected = CommandCoverageTests.VerbByKind.Values
            .Where(verb => verb != "peace-yes")
            .OrderBy(verb => verb, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected, RefusingLines.Keys.OrderBy(verb => verb, StringComparer.Ordinal));

        foreach (var (verb, line) in RefusingLines)
        {
            var session = NewToySession();
            var output = session.Submit(line);

            var result = session.LastOrderResult;
            Assert.True(result is not null, $"{verb}: no typed outcome for '{line}': {string.Join(" | ", output.Lines)}");
            Assert.True(result!.IsRejected, $"{verb}: '{line}' was accepted");
            Assert.Contains(
                output.Lines,
                text => text.Contains($"({result.Code}): {result.Rejection!.Message}", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_stray_peace_treaty_answer_is_refused_before_any_dispatch_and_leaves_no_typed_outcome()
    {
        var session = NewToySession();

        var output = session.Submit("peace-yes");

        Assert.Contains(output.Lines, line => line == "There is no pending peace treaty offer.");
        Assert.Null(session.LastOrderResult);
    }

    [Fact]
    public void Reads_meta_verbs_and_end_leave_no_typed_outcome()
    {
        var session = NewToySession();

        foreach (var line in new[] { "status", "help", "", "status mine", "map", "news", "balance", "save", "load" })
        {
            var output = session.Submit(line);
            Assert.False(output.ShouldExit, line);
            Assert.Null(session.LastOrderResult);
        }
    }

    [Fact]
    public void End_leaves_no_typed_outcome_even_when_a_seat_fell_or_a_battle_was_fought()
    {
        var session = NewToySession();

        for (var round = 0; round < 6; round++)
        {
            session.Submit("end");
            Assert.Null(session.LastOrderResult);
        }
    }

    private static readonly Regex AcceptedKind = new(@"^(?<kind>[a-z]+\.[a-z-]+) accepted", RegexOptions.Compiled);
    private static readonly Regex Rejected = new(@"rejected \((?<code>[a-z.\-]+)\): (?<message>.+)$", RegexOptions.Compiled);

    public static readonly TheoryData<string> Scripts = new()
    {
        "demo.txt",
        "success-fleet.txt",
        "success-trade-offer.txt",
        "success-treaty-load.txt",
    };

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Every_order_line_of_a_fixture_script_leaves_the_typed_outcome_its_transcript_shows(string script)
    {
        var session = ScriptSession(script);
        var accepted = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var line in File.ReadAllLines(CliFixture(script)))
        {
            var verb = line.Trim().Split(' ')[0].ToLowerInvariant();
            var output = session.Submit(line);
            if (output.ShouldExit)
            {
                break;
            }

            var result = session.LastOrderResult;
            var kindAccepted = output.Lines.Select(line2 => AcceptedKind.Match(line2)).LastOrDefault(match => match.Success);
            var moved = output.Lines.Any(text => text.Contains(" moved from (", StringComparison.Ordinal));
            var bought = output.Lines.Any(text => text.Contains(" bought ", StringComparison.Ordinal));
            var transferred = output.Lines.Any(text => text.Contains(" received ", StringComparison.Ordinal));
            var declined = output.Lines.Contains("Peace treaty declined. The war continues.");
            var rejected = output.Lines.Select(line2 => Rejected.Match(line2)).LastOrDefault(match => match.Success);

            if (kindAccepted is not null)
            {
                AssertAccepted(result, verb, line, kindAccepted.Groups["kind"].Value);
                accepted.Add(verb);
            }
            else if (moved)
            {
                AssertAccepted(result, verb, line, "movement.move-army");
                accepted.Add(verb);
            }
            else if (bought)
            {
                AssertAccepted(result, verb, line, "economy.buy-supply");
                accepted.Add(verb);
            }
            else if (transferred)
            {
                AssertAccepted(result, verb, line, "economy.transfer-money");
                accepted.Add(verb);
            }
            else if (declined)
            {
                AssertAccepted(result, verb, line, "diplomacy.decline-peace-treaty");
                accepted.Add(verb);
            }
            else if (rejected is not null)
            {
                Assert.True(result?.IsRejected == true, $"'{line}': a rendered rejection without a typed one");
                Assert.Equal(rejected.Groups["code"].Value, result!.Code!.Value.Value);
                Assert.Equal(rejected.Groups["message"].Value, result.Rejection!.Message);
            }
            else
            {
                Assert.True(result is null, $"'{line}': a typed outcome without a rendered acceptance or rejection");
            }
        }

        var missing = AcceptedBy(script).Where(verb => !accepted.Contains(verb)).ToArray();
        Assert.True(missing.Length == 0, $"{script}: accepted [{string.Join(", ", accepted)}]; missing [{string.Join(", ", missing)}]");
    }

    private static void AssertAccepted(CommandResult? result, string verb, string line, string kind)
    {
        Assert.True(result?.IsAccepted == true, $"'{line}' ({verb}): accepted on the transcript, but no typed acceptance");
        Assert.Equal(kind, result!.CommandKind);
    }

    private static SortedSet<string> AcceptedBy(string script) => script switch
    {
        "demo.txt" => new(StringComparer.Ordinal) { "move", "buy" },
        "success-fleet.txt" => new(StringComparer.Ordinal) { "move-fleet", "attack-fleet", "transfer-money" },
        "success-trade-offer.txt" => new(StringComparer.Ordinal)
        {
            "split-army", "join-armies", "order-city", "recruit-standing", "order-fleet", "propose-trade",
            "propose-alliance", "declare-war", "make-peace", "move", "buy", "disband-army", "besiege-city",
            "mobilize", "join-units", "transfer-money",
        },
        "success-treaty-load.txt" => new(StringComparer.Ordinal) { "move", "attack-army", "peace-yes", "move-fleet", "embark-army", "disembark-army", "recruit-standing", "disband-slot" },
        _ => throw new ArgumentOutOfRangeException(nameof(script)),
    };

    private static string CliFixture(string name) =>
        Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "cli", name);

    private static GameSession ScriptSession(string script)
    {
        if (script is "demo.txt" or "success-fleet.txt")
        {
            return new(CoreTestbed.Toy.World, CoreTestbed.Toy.Ruleset, CoreTestbed.Toy.Scenario);
        }

        var classical = GameDataRepository.Load(ModelTestPaths.DataRoot).Resolve("classical-mediterranean");
        if (script == "success-treaty-load.txt")
        {
            return new GameSession(
                classical.World,
                classical.Ruleset,
                classical.Scenario,
                SaveManager.LoadFile(TreatySavePath, classical.World, classical.Ruleset));
        }

        return new GameSession(
            classical.World,
            classical.Ruleset with
            {
                Flags = classical.Ruleset.Flags with { NewGameTurnOrder = NewGameTurnOrderPolicy.Fixed },
            },
            classical.Scenario,
            seedOverride: 3,
            humanSeatNationId: "macedonia");
    }

    private static string TreatySavePath =>
        Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "saves", "success-treaty-before-attack.json");
}
