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
    public void Every_order_verb_refused_by_the_engine_leaves_its_typed_rejection_and_renders_it()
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
            Assert.Equal(KindOf(verb), result.CommandKind);
            var label = verb switch { "move" => "Move", "buy" => "Purchase", _ => result.CommandKind };
            Assert.Contains(
                output.Lines,
                text => text == $"{label} rejected ({result.Code}): {result.Rejection!.Message}");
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
    public void Reads_and_meta_verbs_leave_no_typed_outcome()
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
    public void End_leaves_no_typed_outcome_round_after_round()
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

    [Fact]
    public void Every_order_line_of_the_fixture_scripts_leaves_the_typed_outcome_its_transcript_shows()
    {
        var acceptedEverywhere = new SortedSet<string>(StringComparer.Ordinal);
        var classical = GameDataRepository.Load(ModelTestPaths.DataRoot).Resolve("classical-mediterranean");
        var tradeOffer = File.ReadAllLines(CliFixture("success-trade-offer.txt"));

        Replay("demo.txt", NewToySession(), File.ReadAllLines(CliFixture("demo.txt")), acceptedEverywhere);
        Replay("success-fleet.txt", NewToySession(), File.ReadAllLines(CliFixture("success-fleet.txt")), acceptedEverywhere);
        Replay("success-treaty-load.txt", NewTreatySession(classical), File.ReadAllLines(CliFixture("success-treaty-load.txt")), acceptedEverywhere);
        Replay("success.txt", NewMacedoniaSession(classical), File.ReadAllLines(CliFixture("success.txt")), acceptedEverywhere);
        Replay("success-trade-offer.txt", NewMacedoniaSession(classical), tradeOffer, acceptedEverywhere);

        var declining = NewMacedoniaSession(classical);
        Replay("success-trade-offer.txt", declining, tradeOffer.TakeWhile(line => line != "accept-offer").ToArray(), acceptedEverywhere);
        Replay("success-decline-offer.txt", declining, File.ReadAllLines(CliFixture("success-decline-offer.txt")), acceptedEverywhere);

        Assert.Equal(
            CommandCoverageTests.VerbByKind.Values.OrderBy(verb => verb, StringComparer.Ordinal),
            acceptedEverywhere);
    }

    private static void Replay(string script, GameSession session, IEnumerable<string> lines, ISet<string> acceptedEverywhere)
    {
        foreach (var line in lines)
        {
            var output = session.Submit(line);
            var verb = line.Trim().Split(' ')[0].ToLowerInvariant();

            var result = session.LastOrderResult;
            var kindAccepted = output.Lines.Select(text => AcceptedKind.Match(text)).LastOrDefault(match => match.Success);
            var moved = output.Lines.Any(text => text.Contains(" moved from (", StringComparison.Ordinal));
            var bought = output.Lines.Any(text => text.Contains(" bought ", StringComparison.Ordinal));
            var transferred = output.Lines.Any(text => text.Contains(" received ", StringComparison.Ordinal));
            var rejected = output.Lines.Select(text => Rejected.Match(text)).LastOrDefault(match => match.Success);

            if (kindAccepted is not null)
            {
                AssertAccepted(result, verb, line, script, kindAccepted.Groups["kind"].Value, acceptedEverywhere);
            }
            else if (moved)
            {
                AssertAccepted(result, verb, line, script, "movement.move-army", acceptedEverywhere);
            }
            else if (bought)
            {
                AssertAccepted(result, verb, line, script, "economy.buy-supply", acceptedEverywhere);
            }
            else if (transferred)
            {
                AssertAccepted(result, verb, line, script, "economy.transfer-money", acceptedEverywhere);
            }
            else if (rejected is not null)
            {
                Assert.True(result?.IsRejected == true, $"{script} '{line}': a rendered rejection without a typed one");
                Assert.Equal(rejected.Groups["code"].Value, result!.Code!.Value.Value);
                Assert.Equal(rejected.Groups["message"].Value, result.Rejection!.Message);
            }
            else
            {
                Assert.True(result is null, $"{script} '{line}': a typed outcome without a rendered acceptance or rejection");
            }

            if (output.ShouldExit)
            {
                break;
            }
        }
    }

    private static void AssertAccepted(
        CommandResult? result, string verb, string line, string script, string kind, ISet<string> acceptedEverywhere)
    {
        Assert.True(result?.IsAccepted == true, $"{script} '{line}' ({verb}): accepted on the transcript, but no typed acceptance");
        Assert.Equal(kind, result!.CommandKind);
        acceptedEverywhere.Add(verb);
    }

    private static string KindOf(string verb) =>
        CommandCoverageTests.VerbByKind.Single(pair => pair.Value == verb).Key;

    private static string CliFixture(string name) =>
        Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "cli", name);


    private static GameSession NewMacedoniaSession(ResolvedScenario classical) =>
        new(
            classical.World,
            classical.Ruleset with
            {
                Flags = classical.Ruleset.Flags with { NewGameTurnOrder = NewGameTurnOrderPolicy.Fixed },
            },
            classical.Scenario,
            seedOverride: 3,
            humanSeatNationId: "macedonia");

    private static GameSession NewTreatySession(ResolvedScenario classical) =>
        new(
            classical.World,
            classical.Ruleset,
            classical.Scenario,
            SaveManager.LoadFile(TreatySavePath, classical.World, classical.Ruleset));

    private static string TreatySavePath =>
        Path.Combine(ModelTestPaths.RepositoryRoot, "tests", "fixtures", "saves", "success-treaty-before-attack.json");
}
