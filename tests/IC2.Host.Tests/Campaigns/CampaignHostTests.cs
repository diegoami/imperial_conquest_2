using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Serialization;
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

    private sealed record Step(string Token, string Verb, JsonObject? Arguments, string Line, bool? Accepted);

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
        Assert.Equal(OrderCodes.NotYourTurn, outcome.Code);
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
        Assert.Equal(1, host.ListCampaigns().Single().TurnIndex);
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
        Assert.DoesNotContain(outcome.Lines, line => line.StartsWith("> ", StringComparison.Ordinal));
        Assert.Equal(1, outcome.Seq);
        Assert.Equal("move south-army-1 3 3", host.Campaign(info.CampaignId).SubmittedLines[0]);
    }

    [Fact]
    public async Task A_refusal_before_the_engine_names_the_code_and_builds_no_line()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);

        var verb = await host.SubmitOrderAsync(NorthToken, "save", Args(("path", "C:\\tmp\\a.json")), null, None);
        var argument = await host.SubmitOrderAsync(
            NorthToken, "move", Args(("army_id", "north-army-1 C:\\tmp\\a.json"), ("x", 1), ("y", 2)), null, None);
        var unknownSeat = host.Campaign(info.CampaignId).Authority.RefuseAct("rome", host.Snapshot(info.CampaignId)!);
        var inactiveSeat = host.Campaign(info.CampaignId).Authority.RefuseAct("south-realm", host.Snapshot(info.CampaignId)!);

        Assert.Equal((OrderCodes.VerbNotAllowed, false), (verb.Code, verb.Accepted));
        Assert.Equal((OrderCodes.InvalidArguments, false), (argument.Code, argument.Accepted));
        Assert.Equal(OrderCodes.UnknownSeat, unknownSeat!.Code);
        Assert.Equal(OrderCodes.NotYourTurn, inactiveSeat!.Code);
        Assert.Empty(host.Campaign(info.CampaignId).SubmittedLines);
        Assert.Equal(0, host.Snapshot(info.CampaignId)!.Seq);
    }

    [Fact]
    public async Task The_same_lines_through_the_host_and_a_direct_session_reach_the_same_state_after_every_line()
    {
        var cases = new (CampaignOptions Options, Dictionary<string, string> Tokens, Step[] Script)[]
        {
            (
                new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))),
                Tokens(("north", NorthToken)),
                new[]
                {
                    new Step(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 2)), "move north-army-1 4 2", true),
                    new Step(NorthToken, "set-tax", Args(("rate", 20)), "set-tax 20", true),
                    new Step(NorthToken, "buy", Args(("army_id", "north-army-1"), ("city_id", "portus"), ("tons", 50)), "buy north-army-1 portus 50", true),
                    new Step(NorthToken, "end", null, "end", true),
                    new Step(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 3)), "move north-army-1 4 3", true),
                    new Step(NorthToken, "declare-war", Args(("nation_id", "south")), "declare-war south", true),
                    new Step(NorthToken, "peace-yes", null, "peace-yes", false),
                    new Step(NorthToken, "end", null, "end", true),
                    new Step(NorthToken, "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), "attack-army north-army-1 south-army-1", null),
                    new Step(NorthToken, "end", null, "end", true),
                }),
            (
                TinyDuelBothExternal(),
                TinyDuelTokens(),
                new[]
                {
                    new Step(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 1), ("y", 2)), "move north-army-1 1 2", true),
                    new Step(NorthToken, "end", null, "end", true),
                    new Step(SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 2)), "move south-army-1 3 2", null),
                    new Step(SouthToken, "end", null, "end", true),
                    new Step(NorthToken, "declare-war", Args(("nation_id", "south-realm")), "declare-war south-realm", true),
                    new Step(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 2), ("y", 2)), "move north-army-1 2 2", true),
                    new Step(NorthToken, "end", null, "end", true),
                }),
        };

        foreach (var (options, tokens, script) in cases)
        {
            var host = NewHost();
            var info = await host.CreateCampaignAsync(options, tokens, None);
            var direct = CampaignSessions.Open(options, Repository, null);

            Assert.Equal(GameStateHash.Compute(direct.State), GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State));

            foreach (var step in script)
            {
                var outcome = await host.SubmitOrderAsync(step.Token, step.Verb, step.Arguments, null, None);
                direct.Submit(step.Line);

                if (step.Accepted is { } expected)
                {
                    Assert.True(outcome.Accepted == expected, $"{step.Line}: {outcome.Code}: {outcome.Message}");
                }
                else if (!outcome.Accepted)
                {
                    Assert.False(string.IsNullOrEmpty(outcome.Code), step.Line);
                }

                Assert.Equal(GameStateHash.Compute(direct.State), GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State));
                Assert.Equal(outcome.StateHash, GameStateHash.Compute(direct.State));
            }

            Assert.Equal(script.Select(step => step.Line), host.Campaign(info.CampaignId).SubmittedLines);
        }
    }

    [Fact]
    public async Task One_external_seat_and_several_are_both_pinned_at_creation_and_computer_seats_never_fall()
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
        Assert.False(singleSeats["south"].HasFallen);
        Assert.Equal("north", single.ActiveNationId);
        Assert.Equal(OrderCodes.NotYourSeat, host.Campaign(single.CampaignId).Authority.RefuseAct("south", host.Snapshot(single.CampaignId)!)!.Code);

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
        var directory = Directory.CreateTempSubdirectory("ic2-t311-");
        try
        {
            var path = Path.Combine(directory.FullName, "eliminated.json");
            SaveManager.WriteFile(path, HotseatSave(nation => nation.Id == "south" ? nation with { Eliminated = true } : nation));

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
            Assert.Equal((OrderCodes.SeatFallen, false), (refused.Code, refused.Accepted));

            var accepted = await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
            Assert.True(accepted.Accepted);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_save_needs_every_human_seat_external_and_no_open_battle()
    {
        var directory = Directory.CreateTempSubdirectory("ic2-t311-");
        try
        {
            var toy = Repository.Resolve("toy-3city");
            var plain = Path.Combine(directory.FullName, "plain.json");
            SaveManager.WriteFile(plain, HotseatSave(null));
            var noHumans = Path.Combine(directory.FullName, "no-humans.json");
            SaveManager.WriteFile(noHumans, HotseatSave(nation => nation with { Control = SeatControl.Ai }));
            var inBattle = Path.Combine(directory.FullName, "in-battle.json");
            SaveManager.WriteFile(inBattle, OpenBattleSave(toy));

            var host = NewHost();

            await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
                new CampaignOptions("example-tiny-duel", null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm)), OpeningSavePath: plain),
                Tokens(("north", NorthToken), ("south", SouthToken)), None));
            await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
                new CampaignOptions(null, null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Computer)), OpeningSavePath: plain),
                Tokens(("north", NorthToken)), None));
            await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
                new CampaignOptions(null, null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm)), OpeningSavePath: noHumans),
                Tokens(("north", NorthToken), ("south", SouthToken)), None));
            await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
                new CampaignOptions(null, null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm)), OpeningSavePath: inBattle),
                Tokens(("north", NorthToken), ("south", SouthToken)), None));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => host.CreateCampaignAsync(
                new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm)), HumanBattleMode.Tactical),
                Tokens(("north", NorthToken)), None));
            Assert.Empty(host.ListCampaigns());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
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

        foreach (var verb in new[] { "save", "load", "quit", "observe", "observer-step", "take-control", "undo", "battle" })
        {
            var outcome = await host.SubmitOrderAsync(NorthToken, verb, Args(("path", "x C:\\tmp\\a.json"), ("unit", "1\n2"), ("x", 3)), null, None);
            Assert.Equal(OrderCodes.VerbNotAllowed, outcome.Code);
            Assert.False(outcome.Accepted);
        }

        var injected = await host.SubmitOrderAsync(
            NorthToken, "move", Args(("army_id", "north-army-1\nsave C:\\tmp\\a.json"), ("x", 1), ("y", 2)), null, None);

        Assert.Equal(OrderCodes.InvalidArguments, injected.Code);
        Assert.Empty(campaign.SubmittedLines);
        Assert.Equal(0, campaign.Seq);
    }

    [Fact]
    public async Task A_stray_engine_refusal_reports_the_session_sentence()
    {
        var host = NewHost();
        var info = await host.CreateCampaignAsync(TinyDuelBothExternal(), TinyDuelTokens(), None);

        var stray = await host.SubmitOrderAsync(NorthToken, "peace-yes", null, null, None);
        var unknownArmy = await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "ghost"), ("x", 1), ("y", 2)), null, None);

        Assert.Equal((OrderCodes.SessionRefused, false), (stray.Code, stray.Accepted));
        Assert.Equal("There is no pending peace treaty offer.", stray.Message);
        Assert.Equal("movement.unknown-army", unknownArmy.Code);
        Assert.Equal(GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State), unknownArmy.StateHash);
    }

    [Fact]
    public void Campaign_ids_are_26_character_ulids_that_sort_by_time()
    {
        var randomness = Enumerable.Range(0, 10).Select(value => (byte)value).ToArray();
        var earlier = CampaignIds.Format(1_000, randomness);
        var later = CampaignIds.Format(2_000, randomness);

        Assert.Equal(26, earlier.Length);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{26}$", earlier);
        Assert.True(string.CompareOrdinal(earlier, later) < 0);

        var generated = Enumerable.Range(0, 200).Select(_ => CampaignIds.NewId()).ToArray();
        Assert.Equal(generated.OrderBy(id => id, StringComparer.Ordinal), generated);
        Assert.Equal(200, generated.Distinct().Count());
    }

    private static SaveGame HotseatSave(Func<NationState, NationState>? nation)
    {
        var toy = Repository.Resolve("toy-3city");
        var session = new GameSession(toy.World, toy.Ruleset, Hotseat(toy));
        Assert.True(session.TryBuildSaveGame(out var save, out var refusal), refusal);
        if (nation is null)
        {
            return save!;
        }

        return save! with
        {
            State = save.State with { Nations = ValueList.From(save.State.Nations.Select(nation)) },
        };
    }

    private static SaveGame OpenBattleSave(ResolvedScenario toy)
    {
        var session = new GameSession(toy.World, toy.Ruleset, toy.Scenario, seedOverride: null, humanSeatNationId: null)
        {
            HumanBattles = HumanBattleMode.Tactical,
        };
        session.Submit("move north-army-1 4 3");
        Assert.Contains(
            session.Submit("attack-army north-army-1 south-army-1").Lines,
            line => line.Contains("the battle opens on the board", StringComparison.Ordinal));
        Assert.True(session.TryBuildSaveGame(out var save, out var refusal), refusal);
        Assert.NotNull(save!.Battle);
        return save;
    }

    private static Scenario Hotseat(ResolvedScenario toy) => toy.Scenario with
    {
        Seats = ValueList.From(toy.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })),
    };
}
