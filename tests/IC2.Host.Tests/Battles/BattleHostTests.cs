using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Orchestration;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Battles;

public sealed class BattleHostTests
{
    private const string North = "north-seat-token-0123456789abcdef";

    private const string South = "south-seat-token-0123456789abcdef";

    private const string East = "east-seat-token-0123456789abcdef";

    private static readonly CancellationToken None = CancellationToken.None;

    private static Dictionary<string, string> Tokens = new(StringComparer.Ordinal)
    {
        ["north"] = North,
        ["south"] = South,
        ["north-realm"] = North,
        ["south-realm"] = South,
        ["east-realm"] = East,
    };

    [Fact]
    public async Task A_battle_gates_orders_on_the_side_to_move_and_refuses_every_strategic_order()
    {
        using var sandbox = new TrioSandbox();
        var host = new GameHost(sandbox.Repository);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("example-tiny-trio", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm), ("east-realm", SeatKind.Llm))),
            Tokens, None);
        var north = Tokens["north-realm"];
        var south = Tokens["south-realm"];
        var east = Tokens["east-realm"];
        Assert.True((await host.SubmitOrderAsync(north, "move", Args(("army_id", "north-army-1"), ("x", 3), ("y", 2)), null, None)).Accepted);
        Assert.True(host.CheckAttack(north, "north-army-1").Value!.Options.Single(option => option.TargetId == "south-army-1").OpensBattle);
        var attack = await host.SubmitOrderAsync(north, "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), "open-1", None);
        var battle = host.Battle(north);
        Assert.True(battle.Open);
        Assert.Equal(("north-realm", "south-realm", "south-realm"), (battle.AttackerNationId, battle.DefenderNationId, battle.SideToMove));
        Assert.Equal("south-realm", battle.Placement);
        var hash = GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State);

        Assert.Equal("not_your_battle_move", (await host.SubmitBattleOrderAsync(north, "end", null, null, None)).Code);
        Assert.Equal("battle_open", (await host.SubmitOrderAsync(east, "set-tax", Args(("rate", 20)), null, None)).Code);
        Assert.Equal("not_your_battle_move", (await host.SubmitBattleOrderAsync(east, "end", null, null, None)).Code);
        Assert.Equal("battle_open", (await host.SubmitOrderAsync(north, "set-tax", Args(("rate", 20)), null, None)).Code);
        Assert.Equal("battle_open", (await host.SubmitOrderAsync(south, "set-tax", Args(("rate", 20)), null, None)).Code);
        Assert.Equal("verb_not_allowed", (await host.SubmitBattleOrderAsync(south, "undo", null, null, None)).Code);
        Assert.Equal("verb_not_allowed", (await host.SubmitBattleOrderAsync(south, "accept", null, null, None)).Code);
        Assert.Equal(hash, GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State));

        Assert.True(attack.Accepted, attack.Message);        var ended = await host.SubmitBattleOrderAsync(south, "end", null, "place-1", None);
        Assert.True(ended.Accepted, ended.Message);
        Assert.Equal("north-realm", host.Battle(north).SideToMove);
        Assert.Equal(ended.Seq, (await host.SubmitBattleOrderAsync(south, "end", null, "place-1", None)).Seq);

        var kinds = host.Feed(info.CampaignId, 0).Select(entry => entry.Kind + (entry.Kind.StartsWith("battle", StringComparison.Ordinal) ? ":" + entry.Actor : "")).ToArray();
        Assert.Contains("battle_opened:north-realm", kinds);
        Assert.Equal(new[] { "battle_to_move:south-realm", "battle_order:south-realm", "battle_to_move:north-realm" }, kinds.Where(kind => kind.StartsWith("battle_", StringComparison.Ordinal)).TakeLast(3));
        Assert.Equal(SeatPhase.InBattle, host.Turns(info.CampaignId).Seats.Single(seat => seat.NationId == "north-realm").Phase);
        Assert.True(host.Status(north).BattleOpen);
    }

    [Fact]
    public async Task A_battle_fought_to_its_end_through_battle_orders_equals_a_direct_session()
    {
        var host = new GameHost(Repository);
        var info = await host.CreateCampaignAsync(new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm))), Tokens, None);
        await OpenToyBattleAsync(host, North);
        var log = await FightAsync(host);

        var final = host.Battle(North);
        Assert.False(final.Open);
        Assert.Contains(host.Feed(info.CampaignId, 0), entry => entry.Kind == "battle_ended" && entry.Data["report"].Contains("Battle ended.", StringComparison.Ordinal));
        Assert.Equal("north", host.Turns(info.CampaignId).ActiveNationId);

        var resolved = Repository.Resolve("toy-3city");
        var session = new GameSession(
            resolved.World,
            resolved.Ruleset,
            resolved.Scenario with { Seats = ValueList.From(resolved.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })) },
            humanBattles: HumanBattleMode.Tactical);
        var lines = host.Feed(info.CampaignId, 0)
            .Where(entry => entry.Kind is "order" or "battle_order" or "turn_ended" or "auto_pass")
            .Select(entry => entry.Data["line"])
            .ToArray();
        Assert.Contains(lines, line => line.StartsWith("battle ", StringComparison.Ordinal));
        foreach (var line in lines)
        {
            session.Submit(line);
        }

        Assert.Equal(GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State), GameStateHash.Compute(session.State));
        Assert.False(session.OpenTacticalBattle is not null);
        Assert.True(log.Contains("attack", StringComparison.Ordinal), log + " || " + string.Join(" / ", host.Feed(info.CampaignId, 0).Where(entry => entry.Kind is "battle_order" or "battle_ended" or "checkpoint_refused").Select(entry => entry.Kind + ":" + entry.Actor + ":" + entry.Data.GetValueOrDefault("line") + ":" + entry.Data.GetValueOrDefault("code") + ":" + entry.Data.GetValueOrDefault("message"))));
    }

    [Fact]
    public async Task A_computer_attack_suspends_the_ai_turn_and_the_defender_fights_outside_its_turn()
    {
        var host = new GameHost(Repository);
        var info = await host.CreateCampaignAsync(new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens, None);
        Assert.True((await host.SubmitOrderAsync(North, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 3)), null, None)).Accepted);
        Assert.True((await host.SubmitOrderAsync(North, "declare-war", Args(("nation_id", "south")), null, None)).Accepted);
        var end = await host.SubmitOrderAsync(North, "end", null, null, None);

        Assert.True(end.Accepted);
        Assert.Contains(end.Lines, line => line.Contains("the battle opens on the board", StringComparison.Ordinal));
        var battle = host.Battle(North);
        Assert.True(battle.Open);
        Assert.Equal(("south", "north", "north"), (battle.AttackerNationId, battle.DefenderNationId, battle.SideToMove));
        var turns = host.Turns(info.CampaignId);
        Assert.Equal("south", turns.ActiveNationId);
        Assert.Equal(SeatPhase.InBattle, turns.Seats.Single(seat => seat.NationId == "north").Phase);
        Assert.Equal("battle_open", (await host.SubmitOrderAsync(North, "set-tax", Args(("rate", 20)), null, None)).Code);

        await FightAsync(host);

        Assert.False(host.Battle(North).Open);
        Assert.Equal("north", host.Turns(info.CampaignId).ActiveNationId);
        var kinds = host.Feed(info.CampaignId, 0).Select(entry => (entry.Kind, entry.Actor)).ToArray();
        Assert.Contains(("battle_opened", "host"), kinds);
        Assert.Contains(("battle_ended", "host"), kinds);
        Assert.Equal("turn_started", kinds.Last().Kind);
    }

    [Fact]
    public async Task No_deadline_passes_while_a_battle_is_open_and_an_admin_general_switch_is_journalled()
    {
        var start = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualHostClock(start);
        var host = new GameHost(Repository, null, clock);
        var info = await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm)), LlmTurnTimeoutSeconds: 60), Tokens, None);
        await OpenToyBattleAsync(host, North);
        clock.Advance(TimeSpan.FromMinutes(3));

        var during = host.Turns(info.CampaignId).Seats.Single(seat => seat.NationId == "north");
        Assert.Null(during.DeadlineUtc);
        Assert.InRange(during.RemainingSeconds!.Value, 59, 60);
        Assert.Equal(0, await host.ExpireTurnsAsync(None));

        var switched = await host.SwitchBattleGeneralAsync(info.CampaignId, "south", None);
        Assert.True(switched.Accepted, switched.Message);
        Assert.Equal("north", host.Battle(North).SideToMove);
        var system = Assert.Single(host.Feed(info.CampaignId, 0), entry => entry.Kind == "battle_general");
        Assert.Equal(("south", "battle general on"), (system.Actor, system.Data["line"]));
        Assert.Equal("not_your_battle_move", (await host.SwitchBattleGeneralAsync(info.CampaignId, "east", None)).Code);

        clock.Advance(TimeSpan.FromMinutes(2));
        var surrender = await host.SubmitBattleOrderAsync(North, "surrender", null, null, None);
        Assert.True(surrender.Accepted, surrender.Message);
        Assert.False(host.Battle(North).Open);

        var after = host.Turns(info.CampaignId).Seats.Single(seat => seat.NationId == "north");
        Assert.Equal(clock.UtcNow.AddSeconds(60), after.DeadlineUtc!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(0, await host.ExpireTurnsAsync(None));
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(1, await host.ExpireTurnsAsync(None));
        Assert.Contains(host.Feed(info.CampaignId, 0), entry => entry.Kind == "auto_pass" && entry.Actor == "north");
    }

    [Fact]
    public async Task A_campaign_with_a_battle_reopens_from_a_half_round_checkpoint_and_from_nothing()
    {
        using var sandbox = new HostSandbox();
        var host = new GameHost(sandbox.Repository, sandbox.HostData);
        var info = await host.CreateCampaignAsync(new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm))), Tokens, None);
        await OpenToyBattleAsync(host, North);
        await host.SubmitBattleOrderAsync(South, "end", null, null, None);
        await host.SubmitBattleOrderAsync(North, "end", null, null, None);
        await host.SubmitBattleOrderAsync(North, "move", Args(("unit", 0), ("x", 0), ("y", 4)), null, None);
        await host.SubmitBattleOrderAsync(North, "end", null, null, None);
        await host.SubmitBattleOrderAsync(South, "move", Args(("unit", 20), ("x", 0), ("y", 9)), null, None);
        await FightAsync(host);
        await host.SubmitOrderAsync(North, "end", null, null, None);
        var expected = GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State);
        var checkpoints = Path.Combine(sandbox.HostData, "campaigns", info.CampaignId, "checkpoints");
        Assert.NotEmpty(Directory.GetFiles(checkpoints));
        var entries = host.Feed(info.CampaignId, 0).Count;

        var fromCheckpoint = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Empty(fromCheckpoint.RecoveryIssues);
        Assert.True(fromCheckpoint.Campaign(info.CampaignId).RecoveredFromSeq > 0);
        Assert.Equal((expected, entries), (GameStateHash.Compute(fromCheckpoint.Snapshot(info.CampaignId)!.State), fromCheckpoint.Feed(info.CampaignId, 0).Count));

        Directory.Delete(checkpoints, recursive: true);
        var fromNothing = new GameHost(sandbox.Repository, sandbox.HostData);
        Assert.Empty(fromNothing.RecoveryIssues);
        Assert.Equal(0, fromNothing.Campaign(info.CampaignId).RecoveredFromSeq);
        Assert.Equal(expected, GameStateHash.Compute(fromNothing.Snapshot(info.CampaignId)!.State));
        Assert.Equal(entries, fromNothing.Feed(info.CampaignId, 0).Count);
    }

    private static async Task OpenToyBattleAsync(GameHost host, string north)
    {
        Assert.True((await host.SubmitOrderAsync(north, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 3)), null, None)).Accepted);
        Assert.True(host.CheckAttack(north, "north-army-1").Value!.Options.Single(option => option.TargetId == "south-army-1").OpensBattle);
        var attack = await host.SubmitOrderAsync(north, "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), "open-1", None);
        Assert.True(attack.Accepted, attack.Message);
        Assert.Equal(attack.Seq, (await host.SubmitOrderAsync(north, "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")), "open-1", None)).Seq);
        Assert.True(host.Battle(north).Open);
    }

    private static async Task<string> FightAsync(GameHost host)
    {
        var log = new StringBuilder();
        for (var step = 0; step < 60 && host.Battle(North).Open; step++)
        {
            var battle = host.Battle(North);
            var mine = Tokens[battle.SideToMove!];
            var side = battle.SideToMove == battle.AttackerNationId ? "attacker" : "defender";
            if (battle.Placement is not null)
            {
                var placed = await host.SubmitBattleOrderAsync(mine, "end", null, null, None);
                Assert.True(placed.Accepted, placed.Message);
                continue;
            }

            var own = battle.Units.First(unit => unit.Side == side);
            var enemy = battle.Units.First(unit => unit.Side != side);
            OrderOutcome outcome;
            var passed = false;
            if (Math.Max(Math.Abs(own.X - enemy.X), Math.Abs(own.Y - enemy.Y)) <= 1)
            {
                outcome = await host.SubmitBattleOrderAsync(mine, "attack", Args(("unit", own.Slot), ("enemy", enemy.Slot)), null, None);
                log.Append("attack ");
            }
            else
            {
                var rows = Math.Sign(enemy.Y - own.Y) * Math.Min(own.Moves, Math.Max(Math.Abs(enemy.Y - own.Y) - 1, 0));
                var columns = Math.Sign(enemy.X - own.X) * Math.Min(own.Moves - Math.Abs(rows), Math.Abs(enemy.X - own.X));
                var (x, y) = (own.X + columns, own.Y + rows);
                passed = battle.Rows[y][x] != '.';
                outcome = passed
                    ? await host.SubmitBattleOrderAsync(mine, "end", null, null, None)
                    : await host.SubmitBattleOrderAsync(mine, "move", Args(("unit", own.Slot), ("x", x), ("y", y)), null, None);
                log.Append("move ");
            }

            Assert.True(outcome.Accepted, outcome.Message);
            if (!passed)
            {
                outcome = await host.SubmitBattleOrderAsync(mine, "end", null, null, None);
                Assert.True(outcome.Accepted, outcome.Message);
            }
        }

        if (host.Battle(North).Open)
        {
            var battle = host.Battle(North);
            var mine = Tokens[battle.SideToMove!];
            Assert.True((await host.SubmitBattleOrderAsync(mine, "surrender", null, null, None)).Accepted);
        }

        return log.ToString();
    }

    private static Dictionary<string, SeatKind> Kinds(params (string Nation, SeatKind Kind)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Kind, StringComparer.Ordinal);
}

internal sealed class TrioSandbox : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ic2-trio-").FullName;

    public TrioSandbox()
    {
        var gameData = Path.Combine(_root, "data");
        foreach (var (folder, name) in new[] { ("worlds", "example-tiny-duel.json"), ("rulesets", "toy-ruleset.json"), ("scenarios", "example-tiny-duel.json") })
        {
            Directory.CreateDirectory(Path.Combine(gameData, folder));
            File.Copy(Path.Combine(DataRoot, folder, name), Path.Combine(gameData, folder, name));
        }

        var world = JsonNode.Parse(File.ReadAllText(Path.Combine(gameData, "worlds", "example-tiny-duel.json")))!;
        world["id"] = "example-tiny-trio";
        world["name"] = "Tiny Trio";
        var nation = (JsonObject)world["nations"]![0]!.DeepClone();
        nation["id"] = "east-realm";
        nation["name"] = "Eastern Realm";
        nation["leaderName"] = "Speaker of the East";
        nation["capitalCityId"] = "east-capital";
        nation["colorHex"] = "#2e7d32";
        world["nations"]!.AsArray().Add(nation);
        var city = (JsonObject)world["cities"]![0]!.DeepClone();
        city["id"] = "east-capital";
        city["name"] = "Eastern Capital";
        city["x"] = 4;
        city["y"] = 0;
        city["owner"] = "east-realm";
        city["allegiance"] = "east-realm";
        world["cities"]!.AsArray().Add(city);
        var army = (JsonObject)world["startingArmies"]![0]!.DeepClone();
        army["id"] = "east-army-1";
        army["nation"] = "east-realm";
        army["x"] = 4;
        army["y"] = 0;
        world["startingArmies"]!.AsArray().Add(army);
        world["turnOrder"]!.AsArray().Add("east-realm");
        File.WriteAllText(Path.Combine(gameData, "worlds", "example-tiny-trio.json"), world.ToJsonString());

        var scenario = JsonNode.Parse(File.ReadAllText(Path.Combine(DataRoot, "scenarios", "example-tiny-duel.json")))!;
        scenario["id"] = "example-tiny-trio";
        scenario["name"] = "Tiny Trio";
        scenario["worldId"] = "example-tiny-trio";
        var seat = (JsonObject)scenario["seats"]![0]!.DeepClone();
        seat["nation"] = "east-realm";
        scenario["seats"]!.AsArray().Add(seat);
        File.WriteAllText(Path.Combine(gameData, "scenarios", "example-tiny-trio.json"), scenario.ToJsonString());

        Repository = GameDataRepository.Load(gameData);
    }

    public GameDataRepository Repository { get; }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
