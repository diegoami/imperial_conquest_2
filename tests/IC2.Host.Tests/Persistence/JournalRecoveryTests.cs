using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Persistence;
using IC2.Engine.Serialization;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Persistence;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Persistence;

public sealed class JournalRecoveryTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static Dictionary<string, SeatKind> Kinds(params (string Nation, SeatKind Kind)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Kind, StringComparer.Ordinal);

    private static Dictionary<string, string> Tokens(params (string Nation, string Token)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Token, StringComparer.Ordinal);

    [Fact]
    public async Task A_reopened_host_reaches_the_uninterrupted_hash_after_every_replayed_entry()
    {
        using var sandbox = new Sandbox(surePeaceOffers: true);
        var repository = sandbox.Repository;
        var host = new GameHost(repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        var id = info.CampaignId;

        for (var round = 0; round < 30; round++)
        {
            Assert.True((await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", round % 2 == 0 ? 20 : 10)), null, None)).Accepted);
            if (round == 7)
            {
                var pass = await host.AutoPassAsync(NorthToken, "auto-pass-1", None);
                Assert.True(pass.Accepted, pass.Code);
            }
            else
            {
                Assert.True((await host.SubmitOrderAsync(NorthToken, "end", null, null, None)).Accepted);
            }
        }

        var attack = await BringTheFightAsync(host, id);
        var journalBefore = host.Campaign(id).Journal;
        var lastCheckpoint = journalBefore.Last(entry => entry.Kind == "checkpoint" && entry.Seq < attack.Seq).Seq;

        if (!attack.Accepted)
        {
            Assert.Fail(attack.Code + ": " + attack.Message + " || armies: " + HostJson.Serialize(host.Armies(NorthToken, null)));
        }
        Assert.True(attack.Seq > lastCheckpoint, "the attack must come after the last checkpoint");
        Assert.True(host.Snapshot(id)!.PendingPeaceOffers.ContainsKey("north"));
        Assert.False(await host.Campaign(id).CheckpointAsync());
        var refused = host.Campaign(id).Journal.Last(entry => entry.Kind == "checkpoint_refused");
        Assert.Equal("Answer the pending peace treaty offer (peace-yes / peace-no) before saving.", refused.Message);

        var campaign = host.Campaign(id);
        var expectedHash = GameStateHash.Compute(campaign.Snapshot.State);
        var expectedSeq = campaign.Seq;
        var lines = campaign.Journal.Where(entry => entry.HasLine).Select(entry => (entry.Seq, entry.StateHash, entry.Line)).ToArray();
        Assert.True(lines.Length > 50, "submissions: " + lines.Length);
        Assert.Contains(campaign.Journal, entry => entry.Kind == "auto_pass");
        Assert.Equal(lines.Length, campaign.SubmittedLines.Count);
        Assert.Equal(lines.Length + 1 + campaign.Journal.Count(entry => entry is { Kind: "checkpoint" or "checkpoint_refused" }),
            File.ReadAllLines(Path.Combine(sandbox.HostData, "campaigns", id, "journal.jsonl")).Length);
        Assert.Single(Directory.GetFiles(Path.Combine(sandbox.HostData, "campaigns", id, "checkpoints")));

        var reopened = new GameHost(repository, sandbox.HostData);
        Assert.Empty(reopened.RecoveryIssues);
        Assert.Equal(new[] { id }, reopened.RecoveredCampaignIds);
        var again = reopened.Campaign(id);
        Assert.Equal(expectedSeq, again.Seq);
        Assert.Equal(expectedHash, GameStateHash.Compute(again.Snapshot.State));
        Assert.Equal(lines.Select(line => line.Line), again.SubmittedLines);
        Assert.Equal(lastCheckpoint, again.RecoveredFromSeq);
        var replayed = lines.Where(line => line.Seq > lastCheckpoint).Select(line => (line.Seq, line.StateHash)).ToArray();
        Assert.True(replayed.Length >= 2, "replayed entries: " + replayed.Length);
        Assert.Equal(replayed, reopened.RecoveryTrace(id)!);
        Assert.True(again.Snapshot.PendingPeaceOffers.ContainsKey("north"));
        Assert.Equal(expectedSeq, reopened.Status(NorthToken).Seq);
        Assert.Empty(again.Events(NorthToken, 0).Events);
        var passAgain = await reopened.AutoPassAsync(NorthToken, "auto-pass-1", None);
        Assert.True(passAgain.Accepted);
        Assert.Equal(expectedSeq, reopened.Campaign(id).Seq);
        var peaceNo = await reopened.SubmitOrderAsync(NorthToken, "peace-no", null, null, None);
        Assert.True(peaceNo.Accepted, peaceNo.Code);
        Assert.Equal(expectedSeq + 1, reopened.Campaign(id).Seq);
    }

    [Fact]
    public async Task Without_checkpoints_the_whole_journal_replays_from_the_opening()
    {
        using var sandbox = new Sandbox(surePeaceOffers: true);
        var repository = sandbox.Repository;
        var host = new GameHost(repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        for (var round = 0; round < 6; round++)
        {
            await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 15)), null, None);
            await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        }

        var expected = host.Campaign(info.CampaignId).StateHash;
        Directory.Delete(Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "checkpoints"), recursive: true);

        var reopened = new GameHost(repository, sandbox.HostData);

        Assert.Empty(reopened.RecoveryIssues);
        var again = reopened.Campaign(info.CampaignId);
        Assert.Equal(0, again.RecoveredFromSeq);
        Assert.Equal(12, reopened.RecoveryTrace(info.CampaignId)!.Count);
        Assert.Equal(expected, again.StateHash);
        Assert.Equal(12, again.SubmittedLines.Count);
    }

    [Fact]
    public async Task A_checkpoint_at_the_start_resumes_to_the_same_state()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        var expected = host.Campaign(info.CampaignId).StateHash;

        Assert.True(await host.Campaign(info.CampaignId).CheckpointAsync());
        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        Assert.Empty(reopened.RecoveryIssues);
        Assert.Equal(0, reopened.Campaign(info.CampaignId).RecoveredFromSeq);
        Assert.Equal(expected, reopened.Campaign(info.CampaignId).StateHash);

        await reopened.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), null, None);
        Assert.True(await reopened.Campaign(info.CampaignId).CheckpointAsync());
        var checkpoints = Directory.GetFiles(Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "checkpoints"));
        Assert.Single(checkpoints);
        Assert.EndsWith("00000001.json", checkpoints[0], StringComparison.Ordinal);

        var twice = new GameHost(sandbox.Repository, sandbox.HostData);

        Assert.Empty(twice.RecoveryIssues);
        Assert.Equal(1, twice.Campaign(info.CampaignId).RecoveredFromSeq);
        Assert.Empty(twice.RecoveryTrace(info.CampaignId)!);
        Assert.Equal(reopened.Campaign(info.CampaignId).StateHash, twice.Campaign(info.CampaignId).StateHash);
        Assert.Equal(1, twice.Campaign(info.CampaignId).Seq);
        Assert.Equal(1, twice.Status(NorthToken).Seq);
        Assert.Equal(reopened.Campaign(info.CampaignId).SubmittedLines, twice.Campaign(info.CampaignId).SubmittedLines);
    }

    [Fact]
    public async Task A_two_seat_campaign_reopens_with_both_tokens()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("example-tiny-duel", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm))),
            Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        await host.SubmitOrderAsync(SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 2)), null, None);
        await host.SubmitOrderAsync(SouthToken, "end", null, null, None);
        var expected = host.Campaign(info.CampaignId).StateHash;

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        Assert.Empty(reopened.RecoveryIssues);
        Assert.Equal("north-realm", reopened.Status(NorthToken).You.NationId);
        Assert.Equal("south-realm", reopened.Status(SouthToken).You.NationId);
        Assert.Equal(expected, reopened.Campaign(info.CampaignId).StateHash);
        Assert.Equal(3, reopened.Campaign(info.CampaignId).SubmittedLines.Count);
    }

    [Fact]
    public async Task Without_a_data_directory_nothing_touches_the_disk()
    {
        using var sandbox = new Sandbox();
        var before = Directory.GetDirectories(Environment.CurrentDirectory).Length;
        var host = new GameHost(sandbox.Repository);

        await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), "request-1", None);
        var blank = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), string.Empty, None);
        var blankAgain = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), string.Empty, None);

        Assert.Empty(host.RecoveryIssues);
        Assert.Empty(host.RecoveredCampaignIds);
        Assert.Equal(before, Directory.GetDirectories(Environment.CurrentDirectory).Length);
        Assert.Equal(2, blank.Seq);
        Assert.Equal(3, blankAgain.Seq);
        var repeat = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), "request-1", None);
        Assert.True(repeat.Accepted);
        Assert.Equal(1, repeat.Seq);
    }

    [Fact]
    public async Task A_refused_create_leaves_no_directory_and_no_token()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);

        await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None));
        await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("rome", SeatKind.Llm))), Tokens(("rome", SouthToken)), None));
        await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("south", SeatKind.Llm))), Tokens(), None));

        Assert.Equal(new[] { Path.Combine(sandbox.HostData, "campaigns", info.CampaignId) }, Directory.GetDirectories(Path.Combine(sandbox.HostData, "campaigns")));
        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Empty(reopened.RecoveryIssues);
        Assert.Equal(new[] { info.CampaignId }, reopened.RecoveredCampaignIds);
        Assert.Equal("north", reopened.Status(NorthToken).You.NationId);
        Assert.Throws<UnknownSeatTokenException>(() => reopened.Status(SouthToken));
    }

    [Fact]
    public async Task An_unusable_checkpoint_falls_back_to_the_opening()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), null, None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        var expected = host.Campaign(info.CampaignId).StateHash;
        var checkpoint = Assert.Single(Directory.GetFiles(Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "checkpoints")));
        File.WriteAllText(checkpoint, "{ not a save");

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        var issue = Assert.Single(reopened.RecoveryIssues);
        Assert.Contains("the checkpoint at seq 2", issue.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { info.CampaignId }, reopened.RecoveredCampaignIds);
        Assert.Equal(0, reopened.Campaign(info.CampaignId).RecoveredFromSeq);
        Assert.Equal(2, reopened.RecoveryTrace(info.CampaignId)!.Count);
        Assert.Equal(expected, reopened.Campaign(info.CampaignId).StateHash);
    }

    [Fact]
    public async Task A_journal_that_cannot_be_written_stops_the_campaign()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), null, None);
        var expected = host.Campaign(info.CampaignId).StateHash;
        var journal = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "journal.jsonl");
        File.SetAttributes(journal, File.GetAttributes(journal) | FileAttributes.ReadOnly);

        try
        {
            await Assert.ThrowsAsync<CampaignBrokenException>(() =>
                host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 10)), null, None));
            await Assert.ThrowsAsync<CampaignBrokenException>(() =>
                host.SubmitOrderAsync(NorthToken, "end", null, null, None));
            Assert.Contains("journal", host.Campaign(info.CampaignId).BrokenReason, StringComparison.Ordinal);
        }
        finally
        {
            File.SetAttributes(journal, File.GetAttributes(journal) & ~FileAttributes.ReadOnly);
        }

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Empty(reopened.RecoveryIssues);
        Assert.Equal(expected, reopened.Campaign(info.CampaignId).StateHash);
    }

    [Fact]
    public async Task An_export_replays_in_a_fresh_campaign_and_in_a_direct_session()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var options = new CampaignOptions("example-tiny-duel", 7UL, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm)));
        var tokens = Tokens(("north-realm", NorthToken), ("south-realm", SouthToken));
        var info = await host.CreateCampaignAsync(options, tokens, None);
        var campaign = host.Campaign(info.CampaignId);
        await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 1), ("y", 2)), null, None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        await host.SubmitOrderAsync(SouthToken, "move", Args(("army_id", "south-army-1"), ("x", 3), ("y", 2)), null, None);
        await host.SubmitOrderAsync(SouthToken, "end", null, null, None);
        await host.SubmitOrderAsync(NorthToken, "declare-war", Args(("nation_id", "south-realm")), null, None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        var expected = campaign.StateHash;

        var target = Directory.CreateTempSubdirectory("ic2-t313-export-").FullName;
        try
        {
            var replay = campaign.ExportReplay(target);

            Assert.Equal(campaign.SubmittedLines, File.ReadAllLines(replay));
            var exported = HostJson.DeserializeStorage<CampaignRecord>(File.ReadAllText(Path.Combine(target, "campaign.json")))!;
            Assert.Equal(campaign.Record().EngineHash, exported.EngineHash);
            Assert.Equal(expected, campaign.StateHash);

            using var fresh = new Sandbox();
            var freshHost = new GameHost(fresh.Repository, fresh.HostData);
            var freshInfo = await freshHost.CreateCampaignAsync(
                new CampaignOptions(exported.OptionsScenarioId, exported.Seed, exported.Seats), tokens, None);
            var freshCampaign = freshHost.Campaign(freshInfo.CampaignId);
            foreach (var entry in campaign.Journal.Where(entry => entry.HasLine))
            {
                var outcome = await freshCampaign.SubmitLineAsync(entry.Actor, entry.Line!, None);
                Assert.Equal(entry.Accepted, outcome.Accepted);
            }

            var direct = CampaignSessions.Open(freshCampaign.Options, fresh.Repository, null);
            foreach (var line in campaign.SubmittedLines)
            {
                direct.Submit(line);
            }

            Assert.Equal(expected, freshCampaign.StateHash);
            Assert.Equal(expected, GameStateHash.Compute(direct.State));
        }
        finally
        {
            Directory.Delete(target, recursive: true);
        }
    }

    [Fact]
    public async Task A_truncated_last_line_is_dropped_and_a_tampered_entry_refuses_to_open()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        for (var round = 0; round < 5; round++)
        {
            await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 15)), null, None);
            await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        }

        await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 25)), null, None);
        var all = host.Campaign(info.CampaignId).Journal;
        var dropped = all.Last(entry => entry.HasLine);
        var before = all.Where(entry => entry.HasLine).Reverse().Skip(1).First();
        var journal = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "journal.jsonl");
        var lines = File.ReadAllLines(journal);
        File.WriteAllLines(journal, lines[..^1].Append(lines[^1][..(lines[^1].Length / 2)]));

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        var issue = Assert.Single(reopened.RecoveryIssues);
        Assert.Contains($"truncated after seq {before.Seq}", issue.Message, StringComparison.Ordinal);
        var again = reopened.Campaign(info.CampaignId);
        Assert.Equal(before.Seq, again.TruncatedAfterSeq);
        Assert.Equal(before.StateHash, again.StateHash);
        Assert.Equal(before.Seq, again.Seq);
        Assert.Equal(File.ReadAllLines(journal).Length, lines.Length - 1);

        var added = await reopened.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 30)), null, None);
        Assert.True(added.Accepted);
        Assert.Equal(dropped.Seq, added.Seq);
        Assert.Equal(lines.Length, File.ReadAllLines(journal).Length);

        var tampered = File.ReadAllLines(journal)
            .Select(line => HostJson.DeserializeStorage<JournalEntry>(line)!)
            .Select(entry => entry.Seq == added.Seq && entry.HasLine ? entry with { StateHash = new string('0', 64) } : entry);
        File.WriteAllLines(journal, tampered.Select(entry => HostJson.SerializeStorage(entry)));

        var refused = new GameHost(sandbox.Repository, sandbox.HostData);

        var refusal = Assert.Single(refused.RecoveryIssues);
        Assert.Equal(info.CampaignId, refusal.CampaignId);
        Assert.Contains($"journal entry {added.Seq}", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(refused.ListCampaigns());
    }

    [Fact]
    public async Task Another_engine_build_is_reported_before_anything_is_replayed()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        var recordPath = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "campaign.json");
        var record = HostJson.DeserializeStorage<CampaignRecord>(File.ReadAllText(recordPath))!;
        File.WriteAllText(recordPath, HostJson.SerializeStorage(record with { EngineHash = new string('f', 64) }));

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        var issue = Assert.Single(reopened.RecoveryIssues);
        Assert.Contains("another engine build", issue.Message, StringComparison.Ordinal);
        Assert.Empty(reopened.ListCampaigns());
        Assert.Equal(EngineFingerprint.Current, record.EngineHash);
        Assert.Equal(64, EngineFingerprint.Current.Length);
    }

    [Fact]
    public async Task The_same_request_id_executes_once_even_after_a_restart()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        var campaign = host.Campaign(info.CampaignId);

        var first = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), "request-7", None);
        var again = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 30)), "request-7", None);
        var other = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 30)), null, None);

        Assert.True(first.Accepted);
        Assert.Equal((first.Accepted, first.Seq, first.StateHash, first.Lines), (again.Accepted, again.Seq, again.StateHash, again.Lines));
        Assert.Equal(2, other.Seq);
        Assert.Single(campaign.Journal, entry => entry.RequestId == "request-7");

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);
        var afterRestart = await reopened.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 30)), "request-7", None);

        Assert.Equal((first.Seq, first.StateHash), (afterRestart.Seq, afterRestart.StateHash));
        Assert.Equal(2, reopened.Campaign(info.CampaignId).Seq);
        Assert.Single(reopened.Campaign(info.CampaignId).Journal, entry => entry.RequestId == "request-7");
    }

    [Fact]
    public async Task Tokens_survive_a_restart_only_by_hash()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);

        Assert.Equal("north", reopened.Status(NorthToken).You.NationId);
        Assert.Throws<UnknownSeatTokenException>(() => reopened.Status(NorthToken + "x"));
        Assert.DoesNotContain(NorthToken, File.ReadAllText(Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "campaign.json")));
    }

    [Fact]
    public async Task Two_seats_sharing_one_token_reserve_nothing()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);

        await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
            new CampaignOptions("example-tiny-duel", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm))),
            Tokens(("north-realm", NorthToken), ("south-realm", NorthToken)), None));

        Assert.Equal("north", host.Status(NorthToken).You.NationId);
        Assert.Equal(info.CampaignId, host.ListCampaigns().Single().CampaignId);
        await Assert.ThrowsAsync<ArgumentException>(() => host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None));
        var fresh = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", SouthToken)), None);
        Assert.Equal("north", host.Status(SouthToken).You.NationId);
        Assert.Equal(2, host.ListCampaigns().Count);
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(sandbox.HostData, "campaigns")).Length);
    }

    [Fact]
    public async Task A_checkpoint_that_cannot_be_written_is_journalled_as_refused()
    {
        using var sandbox = new Sandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), null, None);
        var directory = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "checkpoints");
        var blocked = Path.Combine(directory, "00000002.json.tmp");
        System.IO.Directory.CreateDirectory(blocked);
        try
        {
            var end = await host.SubmitOrderAsync(NorthToken, "end", null, null, None);

            Assert.True(end.Accepted, end.Code);
            var refused = host.Campaign(info.CampaignId).Journal.Last(entry => entry.Kind == "checkpoint_refused");
            Assert.Equal(2, refused.Seq);
            Assert.False(string.IsNullOrEmpty(refused.Message));
            Assert.False(await host.Campaign(info.CampaignId).CheckpointAsync());
            Assert.Empty(Directory.GetFiles(directory, "*.json"));
        }
        finally
        {
            System.IO.Directory.Delete(blocked, recursive: true);
        }

        Assert.True(await host.Campaign(info.CampaignId).CheckpointAsync());
        Assert.Single(Directory.GetFiles(directory, "*.json"));
    }


    private static async Task<OrderOutcome> BringTheFightAsync(GameHost host, string campaignId)
    {
        for (var turn = 0; turn < 6; turn++)
        {
            ArmyRow Army() => host.Armies(NorthToken, null).Single(army => army.Id == "north-army-1");
            var theirs = host.Armies(NorthToken, null).Single(army => army.Id == "south-army-1");
            var mine = Army();
            if (Math.Max(Math.Abs(theirs.X - mine.X), Math.Abs(theirs.Y - mine.Y)) > 1)
            {
                var map = host.Map(NorthToken, 0, 0, 32, 32);
                var step = StepTowards(map, mine.X, mine.Y, theirs.X, theirs.Y);
                if (step != (mine.X, mine.Y))
                {
                    var moved = await host.SubmitOrderAsync(
                        NorthToken, "move", Args(("army_id", "north-army-1"), ("x", step.X), ("y", step.Y)), null, None);
                    Assert.True(moved.Accepted, moved.Code);
                    mine = Army();
                }
            }

            if (Math.Max(Math.Abs(theirs.X - mine.X), Math.Abs(theirs.Y - mine.Y)) <= 1 && mine.Moves > 0)
            {
                return await host.SubmitOrderAsync(
                    NorthToken, "attack-army",
                    Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), "attack-1", None);
            }

            Assert.True((await host.SubmitOrderAsync(NorthToken, "end", null, null, None)).Accepted);
        }

        Assert.Fail("the armies never met");
        return null!;
    }

    private static (int X, int Y) StepTowards(MapView map, int ax, int ay, int tx, int ty)
    {
        var sea = map.Legend
            .Where(entry => entry[2..].StartsWith("sea", StringComparison.Ordinal))
            .Select(entry => entry[0])
            .ToHashSet();
        bool Land(int x, int y) =>
            x >= 0 && y >= 0 && y < map.Rows.Count && x < map.Rows[y].Length && !sea.Contains(map.Rows[y][x]);

        var dx = Math.Sign(tx - ax);
        var dy = Math.Sign(ty - ay);
        foreach (var (x, y) in new[] { (ax + dx, ay + dy), (ax + dx, ay), (ax, ay + dy), (ax + dx, ay - dy), (ax - dx, ay + dy) })
        {
            if ((x, y) != (ax, ay) && Land(x, y))
            {
                return (x, y);
            }
        }

        return (ax, ay);
    }

    private sealed class Sandbox : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("ic2-t313-").FullName;

        public Sandbox(bool surePeaceOffers = false)
        {
            var gameData = Path.Combine(_root, "data");
            HostData = Path.Combine(_root, "host");
            foreach (var (file, name) in new[]
            {
                ("worlds", "toy-3city.json"),
                ("worlds", "example-tiny-duel.json"),
                ("rulesets", "toy-ruleset.json"),
                ("scenarios", "toy-3city.json"),
                ("scenarios", "example-tiny-duel.json"),
            })
            {
                Directory.CreateDirectory(Path.Combine(gameData, file));
                File.Copy(Path.Combine(DataRoot, file, name), Path.Combine(gameData, file, name));
            }

            if (surePeaceOffers)
            {
                var rulesetPath = Path.Combine(gameData, "rulesets", "toy-ruleset.json");
                var ruleset = JsonNode.Parse(File.ReadAllText(rulesetPath))!;
                ruleset["combat"]!["autoPeaceChanceNumerator"] = ruleset["combat"]!["autoPeaceChanceDenominator"]!.GetValue<int>();
                ruleset["combat"]!["autoPeaceLoserUnityThreshold"] = -1;
                ruleset["combat"]!["autoPeaceLoserCityThreshold"] = 0;
                File.WriteAllText(rulesetPath, ruleset.ToJsonString());
                var worldPath = Path.Combine(gameData, "worlds", "toy-3city.json");
                var world = JsonNode.Parse(File.ReadAllText(worldPath))!;
                world["startingArmies"]!.AsArray().Add(new JsonObject
                {
                    ["id"] = "north-reserve",
                    ["nation"] = "north",
                    ["x"] = 2,
                    ["y"] = 1,
                    ["morale"] = 100,
                    ["money"] = 0,
                    ["supplyTons"] = 100,
                    ["moves"] = 5,
                    ["units"] = new JsonArray(new JsonObject
                    {
                        ["mercenaryLabel"] = 0,
                        ["unitTypeId"] = "heavy_infantry",
                        ["troops"] = 15000,
                        ["quality"] = 5,
                        ["name"] = "Reserve",
                    }),
                });
                File.WriteAllText(worldPath, world.ToJsonString());
            }

            Repository = GameDataRepository.Load(gameData);
        }

        public string HostData { get; }

        public GameDataRepository Repository { get; }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
