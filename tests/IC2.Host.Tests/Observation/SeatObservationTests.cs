using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Observation;

/// <summary>#2185: what a seat can see of a city's defence, of changes, of its own orders, and of what happened between its turns.</summary>
public sealed class SeatObservationTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static Dictionary<string, SeatKind> Kinds(params string[] nations) =>
        nations.ToDictionary(nation => nation, _ => SeatKind.Llm, StringComparer.Ordinal);

    private static Dictionary<string, string> Tokens(params (string Nation, string Token)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Token, StringComparer.Ordinal);

    [Fact]
    public async Task The_recorded_pilot_confirms_strengths_changed_cities_and_digests()
    {
        var host = new GameHost(Repository);
        await host.CreateCampaignAsync(
            new CampaignOptions("classical-mediterranean", 270UL, Kinds("seleucid"), HumanBattleMode.Instant), Tokens(("seleucid", NorthToken)), None);
        var seen = Table(host, null).ToDictionary(row => row.Key, row => row.Value, StringComparer.Ordinal);
        var seenAt = 0;
        var sieges = 0;
        var fields = 0;
        foreach (var line in File.ReadLines(Path.Combine(RepositoryRoot, "artifacts", "mcp", "t2184", "commands.jsonl")))
        {
            var command = JsonNode.Parse(line)!;
            var verb = command["verb"]!.GetValue<string>();
            var arguments = command["arguments"]?.DeepClone() as JsonObject;
            int? attacker = null;
            int? defender = null;
            if (verb is "besiege-city" or "attack-army")
            {
                var target = arguments![verb == "besiege-city" ? "city_id" : "target_army_id"]!.GetValue<string>();
                var army = arguments["army_id"]!.GetValue<string>();
                var option = host.CheckAttack(NorthToken, army).Value!.Options.Single(o => o.TargetId == target);
                (attacker, defender) = (option.AttackerStrength, option.DefenderStrength);
                var row = host.Armies(NorthToken, "seleucid").Single(a => a.Id == army);
                Assert.Equal(attacker, verb == "besiege-city" ? row.SiegeStrength : row.FieldStrength);
                Assert.Equal(
                    defender,
                    verb == "besiege-city" ? host.City(NorthToken, target)!.DefenceStrength : host.Armies(NorthToken, null).Single(a => a.Id == target).FieldStrength);
            }

            var before = host.Status(NorthToken);
            var owners = verb == "end" ? Owners(host) : null;
            var outcome = await host.SubmitOrderAsync(NorthToken, verb, arguments, command["requestId"]!.GetValue<string>(), None);
            Assert.Equal(command["accepted"]!.GetValue<bool>(), outcome.Accepted);
            if (attacker is not null)
            {
                var battle = host.Events(NorthToken, outcome.Seq - 1).Events.Single(e => e.Kind == "battle.resolved").Properties;
                Assert.Equal((attacker.ToString(), defender.ToString()), (battle["attackerPower"], battle["defenderPower"]));
                _ = verb == "besiege-city" ? sieges++ : fields++;
            }

            if (owners is null)
            {
                continue;
            }

            foreach (var (id, row) in Table(host, seenAt))
            {
                seen[id] = row;
            }

            seenAt = outcome.Seq;
            var full = Table(host, null);
            Assert.Equal(full.Count, seen.Count);
            Assert.All(full, row => Assert.Equal(WithoutSupply(row.Value), WithoutSupply(seen[row.Key])));

            var after = host.Status(NorthToken);
            var digest = host.TurnDigest(NorthToken)!;
            Assert.True(digest.Complete);
            Assert.Equal((outcome.Seq - 1, outcome.Seq), (digest.FromSeq, digest.ToSeq));
            Assert.Equal(new NumberChange(before.You.Treasury, after.You.Treasury), digest.Treasury);
            Assert.Equal(new NumberChange(before.You.Unity, after.You.Unity), digest.Unity);
            Assert.Equal(new NumberChange(before.You.Cities, after.You.Cities), digest.CitiesHeld);
            Assert.Equal(
                Owners(host).Where(city => owners[city.Key] != city.Value).Select(city => new CityOwnerChange(city.Key, owners[city.Key], city.Value)).OrderBy(change => change.CityId, StringComparer.Ordinal),
                digest.CityOwners);
        }

        Assert.Equal((13, 7), (sieges, fields));
    }

    [Theory]
    [InlineData("south")]
    [InlineData("north")]
    public async Task A_siege_meets_the_defence_the_seat_was_shown(string allegiance)
    {
        using var sandbox = new HostSandbox();
        var save = Path.Combine(Directory.CreateDirectory(Path.Combine(sandbox.HostData, "openings")).FullName, "siege.json");
        SaveManager.WriteFile(save, Opening(sandbox, state => state with
        {
            Cities = ValueList.From(state.Cities.Select(city => city.Id == "meridia" ? city with { Allegiance = allegiance } : city)),
        }));
        var host = new GameHost(sandbox.Repository);
        await host.CreateCampaignAsync(
            new CampaignOptions(null, null, Kinds("north", "south"), HumanBattleMode.Instant, OpeningSavePath: save),
            Tokens(("north", NorthToken), ("south", SouthToken)), None);
        Assert.True((await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 3), ("y", 3)), null, None)).Accepted);

        var shown = host.City(NorthToken, "meridia")!.DefenceStrength;
        var compact = host.CityTable(NorthToken, new CityQuery("south", Compact: true, Near: "north-army-1", Within: 1));
        Assert.Equal(shown.ToString(), Assert.Single(compact.Rows!).Split(',')[Array.IndexOf(compact.Columns!.Split(','), "defenceStrength")]);
        Assert.Equal(allegiance == "north", shown < host.City(SouthToken, "meridia")!.DefenceStrength);

        var siege = await host.SubmitOrderAsync(NorthToken, "besiege-city", Args(("army_id", "north-army-1"), ("city_id", "meridia")), null, None);
        Assert.True(siege.Accepted, siege.Message);
        var battle = host.Events(NorthToken, siege.Seq - 1).Events.Single(e => e.Kind == "battle.resolved");
        Assert.Equal(shown.ToString(), battle.Properties["defenderPower"]);
    }

    [Fact]
    public async Task A_digest_covers_the_other_seats_turn_and_survives_a_restart_at_and_after_the_checkpoint()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var save = Path.Combine(Directory.CreateDirectory(Path.Combine(sandbox.HostData, "openings")).FullName, "two.json");
        SaveManager.WriteFile(save, Opening(sandbox, state => state));
        var info = await host.CreateCampaignAsync(
            new CampaignOptions(null, null, Kinds("north", "south"), HumanBattleMode.Instant, OpeningSavePath: save),
            Tokens(("north", NorthToken), ("south", SouthToken)), None);

        var opening = host.TurnDigest(NorthToken)!;
        Assert.True(opening.Complete);
        Assert.Empty(opening.Battles);
        Assert.False(host.TurnDigest(SouthToken)!.Complete);

        Assert.True((await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 3), ("y", 3)), "n1", None)).Accepted);
        Assert.True((await host.SubmitOrderAsync(NorthToken, "besiege-city", Args(("army_id", "north-army-1"), ("city_id", "meridia")), "n2", None)).Accepted);

        // The window is open and the siege is in the journal only: no checkpoint was written since the opening.
        var open = J(host.TurnDigest(SouthToken));
        Assert.Equal(open, J(new GameHost(sandbox.Repository, sandbox.HostData).TurnDigest(SouthToken)));

        Assert.True((await host.SubmitOrderAsync(NorthToken, "end", null, "n3", None)).Accepted);
        var digest = host.TurnDigest(SouthToken)!;
        Assert.True(digest.Complete);
        var battle = Assert.Single(digest.Battles);
        Assert.Equal(("siege", "north", "meridia"), (battle.Kind, battle.AttackerNationId, battle.DefenderId));
        Assert.Contains(digest.Relations, change => change.NationId == "north" && change.To == "war");
        Assert.NotEmpty(digest.News);

        // A turn boundary: the host reopens from the checkpoint and replays nothing.
        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Equal(3, reopened.Campaign(info.CampaignId).RecoveredFromSeq);
        Assert.Equal(J(digest), J(reopened.TurnDigest(SouthToken)));
        Assert.Equal(J(host.TurnDigest(NorthToken)), J(reopened.TurnDigest(NorthToken)));
        Assert.Equal(3, reopened.Events(SouthToken, 0).HeldAfterSeq);

        // Orders during the turn do not change it, also when the host reopens in the middle of the turn.
        Assert.True((await reopened.SubmitOrderAsync(SouthToken, "set-tax", Args(("rate", 20)), "s1", None)).Accepted);
        var middle = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Equal(J(digest), J(middle.TurnDigest(SouthToken)));
        Assert.Equal(["s1"], middle.SubmittedOrders(SouthToken, null, null).Orders.Select(order => order.RequestId));
        Assert.Equal(["n1", "n2", "n3"], middle.SubmittedOrders(NorthToken, null, null).Orders.Select(order => order.RequestId));

        // A host that lost the digests says so and has one again after the next end of turn.
        Directory.Delete(Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "digests"), recursive: true);
        var bare = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Empty(bare.RecoveryIssues);
        Assert.Null(bare.TurnDigest(SouthToken));
        Assert.True((await bare.SubmitOrderAsync(SouthToken, "end", null, "s2", None)).Accepted);
        Assert.NotNull(bare.TurnDigest(SouthToken));
        Assert.Single(Directory.GetFiles(Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "digests")));
    }

    [Fact]
    public async Task A_digest_is_the_same_when_the_host_died_between_the_journal_and_the_checkpoint()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(new CampaignOptions("toy-3city", null, Kinds("north")), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "end", null, "first", None);
        var folder = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId);
        var kept = new[] { "checkpoints", "digests" }
            .Select(name => Assert.Single(Directory.GetFiles(Path.Combine(folder, name))))
            .Select(path => (Path: path, Text: File.ReadAllText(path)))
            .ToArray();
        await host.SubmitOrderAsync(NorthToken, "end", null, "second", None);
        var digest = host.TurnDigest(NorthToken)!;
        Assert.Equal((1, 2), (digest.FromSeq, digest.ToSeq));

        foreach (var (path, text) in kept)
        {
            Array.ForEach(Directory.GetFiles(Path.GetDirectoryName(path)!), File.Delete);
            File.WriteAllText(path, text);
        }

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Equal(1, reopened.Campaign(info.CampaignId).RecoveredFromSeq);
        Assert.Equal(J(digest), J(reopened.TurnDigest(NorthToken)));
    }

    [Fact]
    public async Task An_order_is_found_by_its_key_and_an_unknown_key_finds_nothing()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds("north")), Tokens(("north", NorthToken)), None);
        var first = await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 20)), "a", None);
        await host.SubmitOrderAsync(NorthToken, "no-such-verb", null, "b", None);
        await host.SubmitOrderAsync(NorthToken, "end", null, "c", None);
        await host.SubmitOrderAsync(NorthToken, "set-tax", Args(("rate", 10)), "d", None);

        var reopened = new GameHost(sandbox.Repository, sandbox.HostData);
        var found = Assert.Single(reopened.SubmittedOrders(NorthToken, null, "a").Orders);
        Assert.Equal((first.Seq, "set-tax 20", true, true), (found.Seq, found.Line, found.Executed, found.Accepted));
        var refused = Assert.Single(reopened.SubmittedOrders(NorthToken, null, "b").Orders);
        Assert.Equal((false, false, "verb_not_allowed"), (refused.Executed, refused.Accepted, refused.Code));
        Assert.Empty(reopened.SubmittedOrders(NorthToken, null, "never-sent").Orders);
        Assert.Equal(["d"], reopened.SubmittedOrders(NorthToken, null, null).Orders.Select(order => order.RequestId));
        Assert.Equal(["b", "c", "d"], reopened.SubmittedOrders(NorthToken, 1, null).Orders.Select(order => order.RequestId));
        Assert.Equal(first.StateHash, reopened.ExecutedOrder(NorthToken, "a")!.StateHash);
        Assert.Null(reopened.ExecutedOrder(NorthToken, "b"));
    }

    [Fact]
    public async Task Training_slots_name_their_city_their_threshold_and_the_army_they_would_join()
    {
        var host = new GameHost(Repository);
        await host.CreateCampaignAsync(
            new CampaignOptions("classical-mediterranean", 270UL, Kinds("seleucid"), HumanBattleMode.Instant), Tokens(("seleucid", NorthToken)), None);
        for (var turn = 0; turn < 6; turn++)
        {
            await host.SubmitOrderAsync(NorthToken, "end", null, null, None);
        }

        var training = host.Nation(NorthToken, "seleucid")!.Training;
        Assert.NotEmpty(training);
        Assert.Contains(training, slot => slot.Ready);
        Assert.Equal(training.Where(slot => slot.Ready).Select(slot => slot.SlotIndex), host.TurnDigest(NorthToken)!.TrainingReady);
        foreach (var slot in training)
        {
            Assert.Equal(slot.StateCode >= slot.ReadyAtStateCode, slot.Ready);
            Assert.Contains(slot, host.City(NorthToken, slot.CityId)!.Training);
        }

        var ready = training.First(slot => slot.Ready);
        var taken = host.Armies(NorthToken, "seleucid")[0].Id;
        var outcome = await host.SubmitOrderAsync(NorthToken, "mobilize", Args(("slot", ready.SlotIndex), ("new_army_id", taken)), null, None);
        Assert.Equal(ready.JoinsArmyId is not null, outcome.Accepted);
        if (ready.JoinsArmyId is null)
        {
            Assert.Equal("recruitment.duplicate-army-id", outcome.Code);
        }

        var waiting = training.FirstOrDefault(slot => !slot.Ready);
        if (waiting is not null)
        {
            Assert.Equal(
                "recruitment.slot-not-ready",
                (await host.SubmitOrderAsync(NorthToken, "mobilize", Args(("slot", waiting.SlotIndex), ("new_army_id", "fresh")), null, None)).Code);
        }
    }

    private static Dictionary<string, string> Table(GameHost host, int? since)
    {
        var table = host.CityTable(NorthToken, new CityQuery(Compact: true, ChangedSinceSeq: since));
        Assert.Empty(table.Cities);
        return table.Rows!.ToDictionary(row => row.Split(',')[0], row => row, StringComparer.Ordinal);
    }

    private static string WithoutSupply(string row) =>
        string.Join(',', row.Split(',').Where((_, index) => index != Array.IndexOf(ReadViews.CityColumns.Split(','), "supplyTons")));

    private static Dictionary<string, string> Owners(GameHost host) =>
        host.Cities(NorthToken, (string?)null).ToDictionary(city => city.Id, city => city.Owner, StringComparer.Ordinal);

    private static SaveGame Opening(HostSandbox sandbox, Func<GameState, GameState> change)
    {
        var toy = sandbox.Repository.Resolve("toy-3city");
        var hotseat = toy.Scenario with
        {
            Seats = ValueList.From(toy.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })),
        };
        Assert.True(new GameSession(toy.World, toy.Ruleset, hotseat).TryBuildSaveGame(out var save, out var refusal), refusal);
        return save! with { State = change(save.State) };
    }

    private static string J<T>(T value) => HostJson.Serialize(value);
}
