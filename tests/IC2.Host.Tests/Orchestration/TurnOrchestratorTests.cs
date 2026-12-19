using IC2.Host.Orders;
using System.Text.Json.Nodes;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Host.Campaigns;
using IC2.Host.Orchestration;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Orchestration;

public sealed class TurnOrchestratorTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, SeatKind> Kinds(params (string Nation, SeatKind Kind)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Kind, StringComparer.Ordinal);

    private static Dictionary<string, string> Tokens(params (string Nation, string Token)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Token, StringComparer.Ordinal);

    private static CampaignOptions Timed(int seconds) => new(
        "example-tiny-duel", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm)), LlmTurnTimeoutSeconds: seconds);

    private static SeatTurnView Seat(CampaignTurnView view, string nation) => view.Seats.Single(seat => seat.NationId == nation);

    [Fact]
    public async Task A_turn_past_its_deadline_is_auto_passed_and_a_pending_offer_lapses()
    {
        using var sandbox = new HostSandbox(surePeaceOffers: true);
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, sandbox.HostData, clock);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm)), Battles: HumanBattleMode.Instant, LlmTurnTimeoutSeconds: 1),
            Tokens(("north", NorthToken)), None);
        var id = info.CampaignId;

        Assert.True((await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 3)), null, None)).Accepted);
        Assert.True((await host.SubmitOrderAsync(
            NorthToken, "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), null, None)).Accepted);
        Assert.True(host.Snapshot(id)!.PendingPeaceOffers.ContainsKey("north"));

        var before = host.Turns(id);
        Assert.False(before.IsPaused);
        Assert.Equal(Start, Seat(before, "north").DeadlineUtc!.Value.AddSeconds(-1));
        Assert.Equal(1, Seat(before, "north").RemainingSeconds!.Value, 0);
        Assert.Equal(SeatPhase.Computer, Seat(before, "south").Phase);
        Assert.False(await host.Campaign(id).ExpireTurnAsync());

        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.True(await host.Campaign(id).ExpireTurnAsync());
        Assert.False(await host.Campaign(id).ExpireTurnAsync());
        var journal = host.Campaign(id).Journal;
        var pass = journal.Single(entry => entry.Kind == "auto_pass");
        Assert.Equal("end", pass.Line);
        Assert.Equal("north", pass.Actor);
        Assert.Single(journal, entry => entry.HasLine && entry.Verb == "end");
        Assert.Empty(host.Snapshot(id)!.PendingPeaceOffers);
        var after = host.Turns(id);
        Assert.Equal(SeatPhase.Active, Seat(after, "north").Phase);
        Assert.Equal(Start.AddSeconds(2), Seat(after, "north").DeadlineUtc!.Value);
        Assert.Contains(host.Feed(id, 0), feed => feed.Kind == "auto_pass" && feed.Actor == "north");
        Assert.Contains(host.Feed(id, 0), feed => feed.Kind == "turn_started" && feed.Actor == "north" && feed.Seq == pass.Seq);
    }

    [Fact]
    public async Task Seats_wait_become_active_pass_time_out_and_the_clock_moves_on()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, null, clock);
        var info = await host.CreateCampaignAsync(
            Timed(1), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var id = info.CampaignId;

        var opening = host.Turns(id);
        Assert.Equal(SeatPhase.Active, Seat(opening, "north-realm").Phase);
        Assert.Equal(SeatPhase.Waiting, Seat(opening, "south-realm").Phase);
        Assert.Equal(Start.AddSeconds(1), Seat(opening, "north-realm").DeadlineUtc!.Value);
        Assert.Equal(1, host.Turns(id).LlmTurnTimeoutSeconds);
        Assert.Null(host.Turns(id).HumanTurnTimeoutSeconds);

        Assert.True((await host.SubmitOrderAsync(NorthToken, "end", null, null, None)).Accepted);
        var moved = host.Turns(id);
        Assert.Equal(SeatPhase.Passed, Seat(moved, "north-realm").Phase);
        Assert.Equal(SeatPhase.Active, Seat(moved, "south-realm").Phase);
        Assert.Null(Seat(moved, "north-realm").DeadlineUtc);

        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal(0, await host.ExpireTurnsAsync());
        clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.True(await host.ExpireTurnsAsync() == 1);
        var timedOut = host.Turns(id);
        Assert.Equal(SeatPhase.TimedOut, Seat(timedOut, "south-realm").Phase);
        Assert.Equal(SeatPhase.Active, Seat(timedOut, "north-realm").Phase);
        Assert.Equal("south-realm", host.Campaign(id).Journal.Single(entry => entry.Kind == "auto_pass").Actor);
        Assert.Equal(
            new[] { "campaign_started", "turn_started", "turn_ended", "turn_started", "auto_pass", "turn_started" },
            host.Feed(id, 0).Select(feed => feed.Kind));
        Assert.Empty(host.Feed(id, host.Feed(id, 0)[^1].Index));
    }

    [Fact]
    public async Task Each_seat_kind_uses_its_own_deadline()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, null, clock);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("example-tiny-duel", null, Kinds(("north-realm", SeatKind.Human), ("south-realm", SeatKind.Llm)),
                LlmTurnTimeoutSeconds: 1, HumanTurnTimeoutSeconds: 30),
            Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);

        Assert.Equal(30, Seat(host.Turns(info.CampaignId), "north-realm").RemainingSeconds!.Value, 0);
        Assert.Null(Seat(host.Turns(info.CampaignId), "south-realm").DeadlineUtc);
        Assert.False(await host.Campaign(info.CampaignId).ExpireTurnAsync());
    }

    [Fact]
    public async Task A_paused_campaign_refuses_acts_keeps_reads_and_freezes_the_deadline()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, sandbox.HostData, clock);
        var info = await host.CreateCampaignAsync(Timed(1), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var id = info.CampaignId;

        await host.PauseAsync(id, None);

        var refused = await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        Assert.Equal((OrderCodes.CampaignPaused, false), (refused.Code, refused.Accepted));
        Assert.Equal(OrderCodes.CampaignPaused, host.Moves(NorthToken, "north-army-1").Refusal!.Code);
        Assert.Equal("north-realm", host.Status(NorthToken).You.NationId);
        Assert.True(host.Turns(id).IsPaused);
        Assert.NotNull(host.Feed(id, 0).Single(feed => feed.Kind == "paused"));
        Assert.Null(Seat(host.Turns(id), "north-realm").DeadlineUtc);
        Assert.Equal(1, Seat(host.Turns(id), "north-realm").RemainingSeconds!.Value, 0);

        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.False(await host.Campaign(id).ExpireTurnAsync());
        var reopenedWhilePaused = new GameHost(sandbox.Repository, sandbox.HostData, clock);
        Assert.True(reopenedWhilePaused.Turns(id).IsPaused);
        Assert.Equal(OrderCodes.CampaignPaused, reopenedWhilePaused.Moves(NorthToken, "north-army-1").Refusal!.Code);

        await reopenedWhilePaused.ResumeAsync(id, None);
        var resumed = reopenedWhilePaused.Turns(id);
        Assert.False(resumed.IsPaused);
        Assert.Equal(Start.AddSeconds(6), Seat(resumed, "north-realm").DeadlineUtc!.Value);
        Assert.Single(reopenedWhilePaused.Feed(id, 0), feed => feed.Kind == "resumed");

        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.False(await reopenedWhilePaused.Campaign(id).ExpireTurnAsync());
        clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.True(await reopenedWhilePaused.Campaign(id).ExpireTurnAsync());
        Assert.Equal(SeatPhase.TimedOut, Seat(reopenedWhilePaused.Turns(id), "north-realm").Phase);
    }

    [Fact]
    public async Task Handing_a_seat_to_a_new_token_rotates_it_without_touching_the_engine()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData, new ManualHostClock(Start));
        var info = await host.CreateCampaignAsync(Timed(60), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var id = info.CampaignId;
        var engineBefore = host.Snapshot(id)!.Seats["north-realm"];

        Assert.Equal("north-realm", host.Status(NorthToken).You.NationId);

        await host.HandOverSeatAsync(id, "north-realm", SeatKind.Human, "the-new-token-0123456789", None);

        Assert.Equal("seat_handed_over", host.Campaign(id).Journal.Last().Kind);
        Assert.Throws<UnknownSeatTokenException>(() => host.Status(NorthToken));
        Assert.Equal("north-realm", host.Status("the-new-token-0123456789").You.NationId);
        Assert.Equal(SeatKind.Human, Seat(host.Turns(id), "north-realm").Kind);
        Assert.Equal(engineBefore.IsEngineHuman, host.Snapshot(id)!.Seats["north-realm"].IsEngineHuman);
        Assert.Equal(engineBefore.IsActive, host.Snapshot(id)!.Seats["north-realm"].IsActive);
        Assert.True((await host.SubmitOrderAsync("the-new-token-0123456789", "set-tax", Args(("rate", 20)), null, None)).Accepted);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.HandOverSeatAsync(id, "north-realm", SeatKind.Computer, "another-token-0123456789", None));
        await Assert.ThrowsAsync<ArgumentException>(() => host.HandOverSeatAsync(id, "north-realm", SeatKind.Llm, SouthToken, None));

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        Assert.Empty(reopened.RecoveryIssues);
        Assert.Throws<UnknownSeatTokenException>(() => reopened.Status(NorthToken));
        Assert.Equal("north-realm", reopened.Status("the-new-token-0123456789").You.NationId);
        Assert.Equal(SeatKind.Human, Seat(reopened.Turns(id), "north-realm").Kind);
    }

    [Fact]
    public async Task The_feed_is_the_same_after_a_restart()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData, new ManualHostClock(Start));
        var info = await host.CreateCampaignAsync(Timed(60), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var id = info.CampaignId;
        await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 1), ("y", 2)), null, None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        await host.SubmitOrderAsync(SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 2)), "south-move", None);
        await host.SubmitOrderAsync(SouthToken, "end", null, null, None);
        var before = host.Feed(id, 0).Select(feed => (feed.Index, feed.Kind, feed.Actor)).ToArray();

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        Assert.Equal(before, reopened.Feed(id, 0).Select(feed => (feed.Index, feed.Kind, feed.Actor)).ToArray());
        Assert.Contains(before, entry => entry.Kind == "turn_started" && entry.Actor == "south-realm");
        var last = reopened.Feed(id, 0)[^1].Index;
        Assert.Empty(reopened.Feed(id, last));
        var third = reopened.Feed(id, 0)[2].Index;
        Assert.Equal(reopened.Feed(id, 0).Skip(3).Select(feed => (feed.Index, feed.Kind)), reopened.Feed(id, third).Select(feed => (feed.Index, feed.Kind)));
    }

    [Fact]
    public async Task A_fallen_seat_finishes_a_one_seat_campaign_but_not_a_two_seat_one()
    {
        using var sandbox = new HostSandbox();
        var toy = sandbox.Repository.Resolve("toy-3city");
        var directory = Path.Combine(sandbox.HostData, "openings");
        Directory.CreateDirectory(directory);
        var oneSeat = Path.Combine(directory, "one-seat.json");
        SaveManager.WriteFile(oneSeat, Eliminated(toy, hotseat: false, "north"));
        var twoSeats = Path.Combine(directory, "two-seats.json");
        SaveManager.WriteFile(twoSeats, Eliminated(toy, hotseat: true, "south"));

        var host = new GameHost(sandbox.Repository, sandbox.HostData, new ManualHostClock(Start));
        var alone = await host.CreateCampaignAsync(
            new CampaignOptions(null, null, Kinds(("north", SeatKind.Llm)), OpeningSavePath: oneSeat), Tokens(("north", NorthToken)), None);
        var pair = await host.CreateCampaignAsync(
            new CampaignOptions(null, null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm)), OpeningSavePath: twoSeats),
            Tokens(("north", "pair-north-token-0123456789"), ("south", "pair-south-token-0123456789")), None);

        var aloneView = host.Turns(alone.CampaignId);
        Assert.True(aloneView.IsGameOver);
        Assert.Equal(SeatPhase.Fallen, Seat(aloneView, "north").Phase);
        Assert.Equal(OrderCodes.GameOver, (await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), null, None)).Code);
        Assert.False(await host.Campaign(alone.CampaignId).ExpireTurnAsync());

        var pairView = host.Turns(pair.CampaignId);
        Assert.False(pairView.IsGameOver);
        Assert.Equal(SeatPhase.Fallen, Seat(pairView, "south").Phase);
        Assert.Equal(SeatPhase.Active, Seat(pairView, "north").Phase);
        Assert.Equal(OrderCodes.SeatFallen, (await host.SubmitOrderAsync("pair-south-token-0123456789", "end", null, null, None)).Code);
        Assert.True((await host.SubmitOrderAsync("pair-north-token-0123456789", "end", null, null, None)).Accepted);
    }

    [Fact]
    public async Task The_turn_clock_auto_passes_on_its_own()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository);
        var info = await host.CreateCampaignAsync(Timed(1), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);

        using (host.StartTurnClock(TimeSpan.FromMilliseconds(40)))
        {
            for (var attempt = 0; attempt < 500 && !host.Campaign(info.CampaignId).Journal.Any(entry => entry.Kind == "auto_pass"); attempt++)
            {
                await Task.Delay(20);
            }
        }

        var journal = host.Campaign(info.CampaignId).Journal;
        Assert.Contains(journal, entry => entry.Kind == "auto_pass");
        Assert.Equal(journal.Count(entry => entry.HasLine), journal.Count(entry => entry.Kind == "auto_pass"));
        Assert.Contains(host.Turns(info.CampaignId).Seats, seat => seat.Phase == SeatPhase.TimedOut);
    }

    [Fact]
    public async Task A_broken_campaign_stops_only_its_own_clock()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, sandbox.HostData, clock);
        var broken = await host.CreateCampaignAsync(Timed(60), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var ticking = await host.CreateCampaignAsync(Timed(1), Tokens(("north-realm", "ticking-north-0123456789"), ("south-realm", "ticking-south-0123456789")), None);
        var journal = Path.Combine(sandbox.HostData, "campaigns", broken.CampaignId, "journal.jsonl");
        File.SetAttributes(journal, File.GetAttributes(journal) | FileAttributes.ReadOnly);
        try
        {
            await Assert.ThrowsAsync<CampaignBrokenException>(() =>
                host.SubmitOrderAsync(NorthToken, "end", null, null, None));
            clock.Advance(TimeSpan.FromSeconds(5));

            Assert.Equal(1, await host.ExpireTurnsAsync());
            Assert.Contains(host.Campaign(ticking.CampaignId).Journal, entry => entry.Kind == "auto_pass");
            Assert.False(await host.Campaign(broken.CampaignId).ExpireTurnAsync());
        }
        finally
        {
            File.SetAttributes(journal, File.GetAttributes(journal) & ~FileAttributes.ReadOnly);
        }
    }

    [Fact]
    public async Task A_client_cannot_take_the_auto_pass_key_as_its_request_id()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, null, clock);
        var info = await host.CreateCampaignAsync(Timed(1), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);

        var refused = await host.SubmitOrderAsync(
            NorthToken, "set-tax", Args(("rate", 20)), CampaignHost.AutoPassPrefix + "0:north-realm", None);

        Assert.Equal((OrderCodes.InvalidArguments, false), (refused.Code, refused.Accepted));
        clock.Advance(TimeSpan.FromSeconds(30));

        Assert.True(await host.Campaign(info.CampaignId).ExpireTurnAsync());
        Assert.Equal(SeatPhase.TimedOut, Seat(host.Turns(info.CampaignId), "north-realm").Phase);
    }

    [Fact]
    public async Task Handing_a_seat_to_the_token_of_another_campaigns_seat_changes_nothing()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData, new ManualHostClock(Start));
        var first = await host.CreateCampaignAsync(Timed(60), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var second = await host.CreateCampaignAsync(
            Timed(60), Tokens(("north-realm", "second-north-0123456789"), ("south-realm", "second-south-0123456789")), None);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.HandOverSeatAsync(first.CampaignId, "north-realm", SeatKind.Human, "second-south-0123456789", None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.HandOverSeatAsync(first.CampaignId, "north-realm", SeatKind.Human, SouthToken, None));

        Assert.Equal("north-realm", host.Status(NorthToken).You.NationId);
        Assert.Equal("south-realm", host.Status("second-south-0123456789").You.NationId);
        Assert.DoesNotContain(host.Campaign(first.CampaignId).Journal, entry => entry.Kind == "seat_handed_over");
        Assert.Equal(2, host.ListCampaigns().Count);
    }

    [Fact]
    public async Task A_timeout_below_one_second_is_refused_and_turns_survive_a_restart()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, sandbox.HostData, clock);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => host.CreateCampaignAsync(
            new CampaignOptions("example-tiny-duel", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm)), LlmTurnTimeoutSeconds: -5),
            Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None));

        var info = await host.CreateCampaignAsync(Timed(30), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        clock.Advance(TimeSpan.FromSeconds(3));
        var before = host.Turns(info.CampaignId);

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData, clock);

        var after = reopened.Turns(info.CampaignId);
        Assert.Equal(before.Seats.Select(seat => (seat.NationId, seat.Phase, seat.Kind)), after.Seats.Select(seat => (seat.NationId, seat.Phase, seat.Kind)));
        Assert.Equal(before.Seats.Select(seat => seat.DeadlineUtc), after.Seats.Select(seat => seat.DeadlineUtc));
        Assert.Equal(before.Seats.Select(seat => seat.TurnStartedUtc), after.Seats.Select(seat => seat.TurnStartedUtc));
    }

    [Fact]
    public async Task An_auto_pass_requested_by_a_client_cannot_take_the_hosts_key()
    {
        using var sandbox = new HostSandbox();
        var clock = new ManualHostClock(Start);
        var host = new GameHost(sandbox.Repository, null, clock);
        var info = await host.CreateCampaignAsync(Timed(1), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);

        var refused = await host.AutoPassAsync(NorthToken, CampaignHost.AutoPassPrefix + "0:north-realm", None);

        Assert.Equal((OrderCodes.InvalidArguments, false), (refused.Code, refused.Accepted));
        Assert.Equal(0, host.Campaign(info.CampaignId).Seq);
        clock.Advance(TimeSpan.FromSeconds(2));

        Assert.True(await host.Campaign(info.CampaignId).ExpireTurnAsync());
        Assert.Equal(SeatPhase.TimedOut, Seat(host.Turns(info.CampaignId), "north-realm").Phase);
    }

    [Fact]
    public async Task A_handover_that_cannot_be_stored_gives_the_seat_its_old_token_back()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData, new ManualHostClock(Start));
        var info = await host.CreateCampaignAsync(Timed(60), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        var journal = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "journal.jsonl");
        File.SetAttributes(journal, File.GetAttributes(journal) | FileAttributes.ReadOnly);

        try
        {
            await Assert.ThrowsAsync<CampaignBrokenException>(() =>
                host.HandOverSeatAsync(info.CampaignId, "north-realm", SeatKind.Human, "new-token-0123456789", None));
            Assert.Equal("north-realm", host.Status(NorthToken).You.NationId);
            Assert.Throws<UnknownSeatTokenException>(() => host.Status("new-token-0123456789"));
        }
        finally
        {
            File.SetAttributes(journal, File.GetAttributes(journal) & ~FileAttributes.ReadOnly);
        }
    }

    [Fact]
    public async Task Every_feed_window_is_a_suffix_of_the_whole_feed()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, null, new ManualHostClock(Start));
        var info = await host.CreateCampaignAsync(Timed(60), Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 1), ("y", 2)), null, None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        await host.PauseAsync(info.CampaignId, None);
        await host.ResumeAsync(info.CampaignId, None);
        await host.SubmitOrderAsync(SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 2)), null, None);
        await host.SubmitOrderAsync(SouthToken, "end", null, null, None);
        var whole = host.Feed(info.CampaignId, 0);

        for (var cursor = 0; cursor <= whole.Count; cursor++)
        {
            var expected = whole.Where(feed => feed.Index > cursor).Select(feed => (feed.Index, feed.Kind, feed.Actor)).ToArray();
            Assert.Equal(expected, host.Feed(info.CampaignId, cursor).Select(feed => (feed.Index, feed.Kind, feed.Actor)).ToArray());
        }

        Assert.Contains(whole, feed => feed.Kind == "paused");
        Assert.Contains(whole, feed => feed.Kind == "resumed");
    }

    private static SaveGame Eliminated(IC2.Engine.Serialization.ResolvedScenario toy, bool hotseat, string nation)
    {
        var scenario = hotseat
            ? toy.Scenario with { Seats = ValueList.From(toy.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })) }
            : toy.Scenario;
        var source = new GameSession(toy.World, toy.Ruleset, scenario);
        Assert.True(source.TryBuildSaveGame(out var save, out var refusal), refusal);
        return save! with
        {
            State = save.State with
            {
                Nations = ValueList.From(save.State.Nations.Select(state =>
                    state.Id == nation ? state with { Eliminated = true } : state)),
            },
        };
    }
}
