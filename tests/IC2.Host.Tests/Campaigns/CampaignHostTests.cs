using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Host.Campaigns;
using IC2.Host.Orders;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Campaigns;

public sealed class CampaignHostTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static GameHost NewHost() => new(Repository);

    private static Dictionary<string, SeatKind> Kinds(params (string Nation, SeatKind Kind)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Kind, StringComparer.Ordinal);

    private static Dictionary<string, string> Tokens(params (string Nation, string Token)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Token, StringComparer.Ordinal);

    private static CampaignOptions TinyDuelBothExternal() =>
        new("example-tiny-duel", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm)));

    private static Dictionary<string, string> TinyDuelTokens() =>
        Tokens(("north-realm", NorthToken), ("south-realm", SouthToken));

    [Fact]
    public async Task The_inactive_seats_order_is_refused_and_leaves_the_state_unchanged()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);
        var before = host.Snapshot(info.CampaignId)!;
        Assert.Equal("north-realm", before.ActiveNationId);

        var outcome = await host.SubmitOrderAsync(
            SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 3)), "request-1", None);

        Assert.False(outcome.Accepted);
        Assert.Equal("not_your_turn", outcome.Code);
        Assert.Equal("move", outcome.Verb);
        Assert.Equal(0, outcome.Seq);
        Assert.Equal("request-1", outcome.RequestId);
        var after = host.Snapshot(info.CampaignId)!;
        Assert.Same(before.State, after.State);
        Assert.Equal(GameStateHash.Compute(before.State), outcome.StateHash);
        Assert.Empty(host.Campaign(info.CampaignId).SubmittedLines);
    }

    [Fact]
    public async Task End_turn_by_the_active_seat_reaches_the_other_external_seat_and_back()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);

        var first = await host.SubmitOrderAsync(NorthToken, "end", null, null, None);

        Assert.True(first.Accepted);
        Assert.Equal(1, first.Seq);
        Assert.Equal("south-realm", host.Snapshot(info.CampaignId)!.ActiveNationId);

        var second = await host.SubmitOrderAsync(SouthToken, "end", null, null, None);

        Assert.True(second.Accepted);
        Assert.Equal("north-realm", host.Snapshot(info.CampaignId)!.ActiveNationId);
        Assert.Equal(new[] { "end", "end" }, host.Campaign(info.CampaignId).SubmittedLines);
        Assert.Equal(1, host.Snapshot(info.CampaignId)!.State.Calendar.TurnIndex);
    }

    [Fact]
    public async Task An_engine_rejection_comes_back_typed_with_the_engine_code()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);

        var outcome = await host.SubmitOrderAsync(
            NorthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 3)), null, None);

        Assert.False(outcome.Accepted);
        Assert.Equal("movement.not-your-army", outcome.Code);
        Assert.Contains("south-realm", outcome.Message);
        Assert.NotEmpty(outcome.Lines);
        Assert.Equal(1, outcome.Seq);
        Assert.Equal("move south-army-1 3 3", host.Campaign(info.CampaignId).SubmittedLines[0]);
    }

    [Fact]
    public async Task A_host_refusal_names_the_argument_and_builds_no_line()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);

        var verb = await host.SubmitOrderAsync(NorthToken, "save", Args(("path", "C:\\tmp\\a.json")), null, None);
        var argument = await host.SubmitOrderAsync(
            NorthToken, "move", Args(("army_id", "north-army-1 C:\\tmp\\a.json"), ("x", 1), ("y", 2)), null, None);

        Assert.Equal(("verb_not_allowed", false), (verb.Code, verb.Accepted));
        Assert.Equal((OrderGateway.InvalidArguments, false), (argument.Code, argument.Accepted));
        Assert.Empty(host.Campaign(info.CampaignId).SubmittedLines);
        Assert.Equal(0, host.Snapshot(info.CampaignId)!.Seq);
    }

    [Fact]
    public async Task The_same_lines_through_the_host_and_a_direct_session_reach_the_same_state_after_every_line()
    {
        var cases = new (CampaignOptions Options, Dictionary<string, string> Tokens, (string Token, string Verb, JsonObject? Arguments, string Line)[] Script)[]
        {
            (
                new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))),
                Tokens(("north", NorthToken)),
                new (string, string, JsonObject?, string)[]
                {
                    (NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 2)), "move north-army-1 4 2"),
                    (NorthToken, "set-tax", Args(("rate", 20)), "set-tax 20"),
                    (NorthToken, "buy", Args(("army_id", "north-army-1"), ("city_id", "portus"), ("tons", 50)), "buy north-army-1 portus 50"),
                    (NorthToken, "end", null, "end"),
                    (NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 3)), "move north-army-1 4 3"),
                    (NorthToken, "declare-war", Args(("nation_id", "south")), "declare-war south"),
                    (NorthToken, "peace-yes", null, "peace-yes"),
                    (NorthToken, "end", null, "end"),
                    (NorthToken, "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), "attack-army north-army-1 south-army-1"),
                    (NorthToken, "end", null, "end"),
                }),
            (
                TinyDuelBothExternal(),
                TinyDuelTokens(),
                new (string, string, JsonObject?, string)[]
                {
                    (NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 1), ("y", 2)), "move north-army-1 1 2"),
                    (NorthToken, "end", null, "end"),
                    (SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 2)), "move south-army-1 3 2"),
                    (SouthToken, "end", null, "end"),
                    (NorthToken, "declare-war", Args(("nation_id", "south-realm")), "declare-war south-realm"),
                    (NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 2), ("y", 2)), "move north-army-1 2 2"),
                    (NorthToken, "end", null, "end"),
                }),
        };

        foreach (var (options, tokens, script) in cases)
        {
            var host = NewHost();
            var info = await host.CreateCampaignAsync(options, tokens, None);
            var direct = CampaignSessions.Open(options, Repository);

            Assert.Equal(GameStateHash.Compute(direct.State), GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State));

            foreach (var (token, verb, arguments, line) in script)
            {
                var outcome = await host.SubmitOrderAsync(token, verb, arguments, null, None);
                direct.Submit(line);

                Assert.True(outcome.Accepted || !string.IsNullOrEmpty(outcome.Code), outcome.Code);
                Assert.Equal(GameStateHash.Compute(direct.State), GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State));
                Assert.Equal(outcome.StateHash, GameStateHash.Compute(direct.State));
            }

            Assert.Equal(script.Select(step => step.Line), host.Campaign(info.CampaignId).SubmittedLines);
        }
    }

    [Fact]
    public async Task One_external_seat_and_several_are_both_pinned_at_creation()
    {
        var host = NewHost();

        var single = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        var several = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Human), ("south", SeatKind.Llm))),
            Tokens(("north", "first-north-token-0123456789"), ("south", "first-south-token-0123456789")), None);

        var singleSeats = host.Snapshot(single.CampaignId)!.Seats;
        Assert.Equal(SeatKind.Llm, singleSeats["north"].Kind);
        Assert.True(singleSeats["north"].IsEngineHuman);
        Assert.Equal(SeatKind.Computer, singleSeats["south"].Kind);
        Assert.False(singleSeats["south"].IsEngineHuman);
        Assert.Equal("north", single.ActiveNationId);

        var severalSeats = host.Snapshot(several.CampaignId)!.Seats;
        Assert.Equal(SeatKind.Human, severalSeats["north"].Kind);
        Assert.True(severalSeats["north"].IsEngineHuman);
        Assert.Equal(SeatKind.Llm, severalSeats["south"].Kind);
        Assert.True(severalSeats["south"].IsEngineHuman);

        Assert.Equal(2, host.ListCampaigns().Count);
    }

    [Fact]
    public async Task A_campaign_opened_from_a_save_reports_an_eliminated_seat_as_fallen_and_refuses_its_orders()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("ic2-t311-").FullName, "eliminated.json");
        var toy = Repository.Resolve("toy-3city");
        var hotseat = toy.Scenario with
        {
            Seats = ValueList.From(toy.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })),
        };
        var source = new GameSession(toy.World, toy.Ruleset, hotseat);
        Assert.True(source.TryBuildSaveGame(out var save, out _));
        var eliminated = save! with
        {
            State = save.State with
            {
                Nations = ValueList.From(save.State.Nations.Select(nation =>
                    nation.Id == "south" ? nation with { Eliminated = true } : nation)),
            },
        };
        SaveManager.WriteFile(path, eliminated);

        var host = NewHost();
        var info = await host.CreateCampaignAsync(
            new CampaignOptions(null, null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm)), OpeningSavePath: path),
            Tokens(("north", NorthToken), ("south", SouthToken)), None);

        var snapshot = host.Snapshot(info.CampaignId)!;
        Assert.Equal("toy-3city", info.ScenarioId);
        Assert.True(snapshot.Seats["south"].HasFallen);
        Assert.False(snapshot.Seats["north"].HasFallen);
        Assert.Equal("north", snapshot.ActiveNationId);

        var refused = await host.SubmitOrderAsync(SouthToken, "end", null, null, None);
        Assert.Equal(("seat_fallen", false), (refused.Code, refused.Accepted));

        var accepted = await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        Assert.True(accepted.Accepted);
    }

    [Fact]
    public async Task A_campaign_needs_a_token_per_external_seat_and_a_playable_nation()
    {
        var host = NewHost();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.CreateCampaignAsync(TinyDuelBothExternal(), Tokens(("north-realm", NorthToken)), None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.CreateCampaignAsync(new CampaignOptions("toy-3city", null, Kinds(("rome", SeatKind.Llm))), Tokens(("rome", NorthToken)), None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.CreateCampaignAsync(new CampaignOptions("toy-3city", null, Kinds()), Tokens(), None));
        await Assert.ThrowsAsync<UnknownSeatTokenException>(() =>
            host.SubmitOrderAsync("no-such-token", "end", null, null, None));
        Assert.Empty(host.ListCampaigns());
    }

    [Fact]
    public async Task Orders_outside_the_order_set_never_reach_the_engine_whatever_the_arguments()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);
        var campaign = host.Campaign(info.CampaignId);
        var linesBefore = campaign.SubmittedLines.Count;

        foreach (var verb in new[] { "save", "load", "quit", "observe", "observer-step", "take-control", "undo", "battle" })
        {
            var outcome = await host.SubmitOrderAsync(NorthToken, verb, Args(("path", "x C:\\tmp\\a.json"), ("unit", "1\n2"), ("x", 3)), null, None);
            Assert.Equal(OrderGateway.VerbNotAllowed, outcome.Code);
            Assert.False(outcome.Accepted);
        }

        var injected = await host.SubmitOrderAsync(
            NorthToken, "move", Args(("army_id", "north-army-1\nsave C:\\tmp\\a.json"), ("x", 1), ("y", 2)), null, None);
        Assert.Equal(OrderGateway.InvalidArguments, injected.Code);

        Assert.Equal(linesBefore, campaign.SubmittedLines.Count);
        Assert.Equal(0, campaign.Seq);
    }

    [Fact]
    public async Task A_rejected_or_refused_order_reports_the_engine_message_and_no_seat_falls_silently()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);

        var stray = await host.SubmitOrderAsync(NorthToken, "peace-yes", null, null, None);
        var unknownArmy = await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "ghost"), ("x", 1), ("y", 2)), null, None);

        Assert.Equal(("refused", false), (stray.Code, stray.Accepted));
        Assert.Contains("There is no pending peace treaty offer.", stray.Lines);
        Assert.Equal("movement.unknown-army", unknownArmy.Code);
        Assert.Equal(GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State), unknownArmy.StateHash);
    }

    [Fact]
    public void Campaign_ids_are_sortable_26_character_ulids()
    {
        var first = CampaignIds.NewId();
        var second = CampaignIds.NewId();

        Assert.Equal(26, first.Length);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{26}$", first);
        Assert.True(string.CompareOrdinal(first, second) <= 0);
    }
}
