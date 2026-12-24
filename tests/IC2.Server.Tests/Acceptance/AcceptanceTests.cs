using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Orders;
using IC2.Host.Orchestration;
using IC2.Server.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace IC2.Server.Tests.Acceptance;

public sealed class AcceptanceTests
{
    private const ulong Seed = 5UL;

    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly JsonObject Tax = Order("""{"tool": "set_tax", "arguments": {"rate": 20}}""");

    private static readonly Lazy<Task<(string[] Journal, string CampaignId, IReadOnlyDictionary<string, string> Seats)>> Italy = new(RunItalyAsync);

    [Fact]
    public async Task The_attack_tool_besieges_a_city()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var campaign = await CreateAsync(http, factory.AdminToken, "toy-3city", new Dictionary<string, string> { ["north"] = "llm" });
        await using var north = await ConnectAsync(factory, campaign.Seat("north"));
        var own = await CallAsync(north, "attack", new JsonObject { ["attacker_id"] = "north-army-1", ["target_id"] = "arx" });
        Assert.Equal("battle.own-city", own.GetProperty("code").GetString());
        var far = await CallAsync(north, "attack", new JsonObject { ["attacker_id"] = "north-army-1", ["target_id"] = "meridia" });
        Assert.Equal("battle.siege-not-adjacent", far.GetProperty("code").GetString());

        var moved = await CallAsync(north, "move_unit", new JsonObject { ["unit_id"] = "north-army-1", ["x"] = 3, ["y"] = 3 });
        Assert.True(moved.GetProperty("accepted").GetBoolean(), moved.ToString());

        var siege = await CallAsync(north, "attack", new JsonObject { ["attacker_id"] = "north-army-1", ["target_id"] = "meridia" });

        Assert.True(siege.GetProperty("accepted").GetBoolean(), siege.ToString());
        Assert.Equal("besiege-city", siege.GetProperty("verb").GetString());

        var unknown = await CallAsync(north, "attack", new JsonObject { ["attacker_id"] = "north-army-1", ["target_id"] = "nowhere" });
        Assert.Equal("invalid_arguments", unknown.GetProperty("code").GetString());
        Assert.Equal("No army, fleet or city has the id 'nowhere'.", unknown.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Three_seats_and_a_human_seat_play_three_rounds_of_italy_like_a_direct_session()
    {
        var (lines, _, seats) = await Italy.Value;
        var entries = lines.Select(line => JsonNode.Parse(line)!).ToArray();
        var external = seats.Keys.ToArray();
        Assert.Equal(12, entries.Count(entry => entry["verb"]?.GetValue<string>() == "end" && external.Contains(entry["actor"]!.GetValue<string>())));
        Assert.DoesNotContain(entries, entry => entry["code"]?.GetValue<string>() is "not_your_turn" or "not_your_battle_move");
        var active = entries[0]["activeNationId"]!.GetValue<string>();
        var toMove = entries[0]["battleToMove"]?.GetValue<string>();
        foreach (var entry in entries)
        {
            if (entry["kind"]!.GetValue<string>() == "order" && external.Contains(entry["actor"]!.GetValue<string>()))
            {
                var moved = entry["verb"]!.GetValue<string>() == "battle" ? toMove : active;
                Assert.True(moved == entry["actor"]!.GetValue<string>(), $"{entry["actor"]} gave {entry["line"]} when {moved} was to move.");
            }

            active = entry["activeNationId"]?.GetValue<string>() ?? active;
            toMove = entry["battleOpen"]?.GetValue<bool>() == false ? null : entry["battleToMove"]?.GetValue<string>() ?? toMove;
        }

        var session = Direct("italy-500bc", seats, Seed);
        foreach (var entry in entries.Where(entry => entry["line"] is not null))
        {
            session.Submit(entry["line"]!.GetValue<string>());
            Assert.Equal(entry["stateHash"]!.GetValue<string>(), GameStateHash.Compute(session.State));
        }
    }

    [Fact]
    public async Task A_second_run_of_the_three_seat_scenario_is_byte_identical()
    {
        var (first, _, _) = await Italy.Value;

        Assert.Equal(first, (await RunItalyAsync()).Journal);
    }

    private static async Task<(string[] Journal, string CampaignId, IReadOnlyDictionary<string, string> Seats)> RunItalyAsync()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var campaign = await ItalyAsync(http, factory.AdminToken);
        await PlayItalyAsync(factory, campaign);
        return (Journal(factory, campaign.CampaignId).Select(WithoutTime).ToArray(), campaign.CampaignId, campaign.Seats);
    }

    [Fact]
    public async Task Two_seats_fight_a_field_battle_and_a_computer_attack_suspends_and_resumes()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var fought = await CreateAsync(http, factory.AdminToken, "toy-3city", new Dictionary<string, string> { ["north"] = "llm", ["south"] = "llm" });
        await using var north = await ConnectAsync(factory, fought.Seat("north"));
        await using var south = await ConnectAsync(factory, fought.Seat("south"));
        var walk = Order("""{"tool": "move_unit", "arguments": {"unit_id": "north-army-1", "x": 4, "y": 3}}""");
        var attack = Order("""{"tool": "attack", "arguments": {"attacker_id": "north-army-1", "target_id": "south-army-1"}}""");
        await Task.WhenAll(
            PlayAsync(north, [new Line(0, [walk, attack])], Battle("""{"tool": "battle_order", "arguments": {"action": "end"}}""", """{"tool": "battle_order", "arguments": {"action": "move", "unit": 0, "x": 0, "y": 4}}""", """{"tool": "battle_order", "arguments": {"action": "end"}}""")),
            PlayAsync(south, [new Line(0, [Tax])], Battle("""{"tool": "battle_order", "arguments": {"action": "end"}}""", """{"tool": "battle_order", "arguments": {"action": "surrender"}}""")));

        var suspended = await CreateAsync(http, factory.AdminToken, "toy-3city", new Dictionary<string, string> { ["north"] = "llm" });
        await using var defender = await ConnectAsync(factory, suspended.Seat("north"));
        await PlayAsync(
            defender,
            [new Line(0, [walk, Order("""{"tool": "diplomacy_order", "arguments": {"verb": "declare-war", "arguments": {"nation_id": "south"}}}""")])],
            Battle("""{"tool": "battle_order", "arguments": {"action": "end"}}""", """{"tool": "battle_order", "arguments": {"action": "surrender"}}"""));

        foreach (var campaign in new[] { fought, suspended })
        {
            var entries = Journal(factory, campaign.CampaignId);
            if (campaign.CampaignId == fought.CampaignId)
            {
                Assert.Contains(entries, entry => entry["line"]?.GetValue<string>() == "battle move 0 0 4");
            }
            else
            {
                Assert.Contains(entries, entry => entry["verb"]?.GetValue<string>() == "end" && entry["battleOpen"]?.GetValue<bool>() == true);
            }

            Assert.Contains(entries, entry => entry["battleReport"] is not null);
            var expected = entries.Last(entry => entry["stateHash"] is not null)["stateHash"]!.GetValue<string>();
            Directory.Delete(Path.Combine(factory.DataDirectory, "campaigns", campaign.CampaignId, "checkpoints"), recursive: true);
            var replayed = new GameHost(GameData(), factory.DataDirectory);
            Assert.Empty(replayed.RecoveryIssues);
            Assert.Equal(expected, GameStateHash.Compute(replayed.Snapshot(campaign.CampaignId)!.State));
        }
    }

    [Fact]
    public async Task A_human_seat_and_an_mcp_seat_play_the_tiny_duel_for_five_rounds()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var campaign = await CreateAsync(http, factory.AdminToken, "example-tiny-duel", new Dictionary<string, string> { ["north-realm"] = "human", ["south-realm"] = "llm" });
        await using var human = await ConnectAsync(factory, campaign.Seat("north-realm"));
        await using var model = await ConnectAsync(factory, campaign.Seat("south-realm"));

        await Task.WhenAll(PlayAsync(human, Rounds(5)), PlayAsync(model, Rounds(5)));

        var entries = Journal(factory, campaign.CampaignId);
        var ends = entries.Where(entry => entry["verb"]?.GetValue<string>() == "end" && entry["actor"]!.GetValue<string>() == "north-realm").ToArray();
        Assert.Equal(5, ends.Length);
        Assert.All(ends, end => Assert.Equal("south-realm", end["activeNationId"]!.GetValue<string>()));
        Assert.Equal(5, entries.Count(entry => entry["verb"]?.GetValue<string>() == "end" && entry["actor"]!.GetValue<string>() == "south-realm"));
    }

    [Fact]
    public async Task The_host_restarts_mid_campaign_after_an_auto_pass_and_after_the_last_checkpoint()
    {
        var directory = Directory.CreateTempSubdirectory("ic2-acceptance-");
        var data = Path.Combine(directory.FullName, "host");
        var clock = new ManualHostClock(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["north-realm"] = "north-seat-token-0123456789abcdef",
            ["south-realm"] = "south-seat-token-0123456789abcdef",
        };
        try
        {
            var host = new GameHost(GameData(), data, clock);
            var info = await host.CreateCampaignAsync(
                new CampaignOptions("example-tiny-duel", Seed, tokens.Keys.ToDictionary(nation => nation, _ => SeatKind.Llm, StringComparer.Ordinal), LlmTurnTimeoutSeconds: 60),
                tokens, None);
            var before = new List<(string Origin, string Hash)>();
            void Remember(GameHost current, string origin)
            {
                var hash = GameStateHash.Compute(current.Snapshot(info.CampaignId)!.State);
                Assert.DoesNotContain(before, item => item.Hash == hash);
                before.Add((origin, hash));
            }

            await host.SubmitOrderAsync(tokens["north-realm"], "set-tax", Args(("rate", 20)), "n1", None);
            clock.Advance(TimeSpan.FromSeconds(61));
            Assert.Equal(1, await host.ExpireTurnsAsync(None));
            Remember(host, "auto-pass");
            Assert.Equal(1, host.Feed(info.CampaignId, 0).Count(entry => entry.Kind == "auto_pass"));
            host = new GameHost(GameData(), data, clock);
            Assert.Equal(before.Last().Hash, GameStateHash.Compute(host.Snapshot(info.CampaignId)!.State));
            Assert.Equal("south-realm", host.Status(tokens["north-realm"]).ActiveNationId);

            await host.SubmitOrderAsync(tokens["south-realm"], "set-tax", Args(("rate", 30)), "s1", None);
            await host.SubmitOrderAsync(tokens["south-realm"], "end", null, "s2", None);
            Remember(host, "checkpoint");
            await host.SubmitOrderAsync(tokens["north-realm"], "set-tax", Args(("rate", 10)), "n2", None);
            Remember(host, "after the last checkpoint");
            var kinds = host.Feed(info.CampaignId, 0).Select(entry => (entry.Kind, entry.Actor, entry.Index)).ToArray();

            var reopened = new GameHost(GameData(), data, clock);
            Assert.Empty(reopened.RecoveryIssues);
            Assert.Equal(before.Last().Hash, GameStateHash.Compute(reopened.Snapshot(info.CampaignId)!.State));
            Assert.Equal("north-realm", reopened.Status(tokens["north-realm"]).You.NationId);
            Assert.Equal("south-realm", reopened.Status(tokens["south-realm"]).You.NationId);
            Assert.Equal(kinds, reopened.Feed(info.CampaignId, 0).Select(entry => (entry.Kind, entry.Actor, entry.Index)).ToArray());
            Assert.True((await reopened.SubmitOrderAsync(tokens["north-realm"], "set-tax", Args(("rate", 10)), "n2", None)).Accepted);
            Assert.Equal(before.Last().Hash, GameStateHash.Compute(reopened.Snapshot(info.CampaignId)!.State));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_seat_acting_out_of_turn_or_in_another_battle_move_is_refused_and_changes_nothing()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var campaign = await CreateAsync(http, factory.AdminToken, "example-tiny-duel", new Dictionary<string, string> { ["north-realm"] = "llm", ["south-realm"] = "llm" });
        var other = await CreateAsync(http, factory.AdminToken, "example-tiny-duel", new Dictionary<string, string> { ["north-realm"] = "llm" });
        await using var north = await ConnectAsync(factory, campaign.Seat("north-realm"));
        await using var south = await ConnectAsync(factory, campaign.Seat("south-realm"));
        var status = await CallAsync(north, "get_status");
        var hash = status.GetProperty("seq").GetInt32();

        foreach (var (tool, arguments) in Orders())
        {
            var refused = await CallAsync(south, tool, arguments);
            Assert.Equal((tool == "battle_order" ? "no_battle" : "not_your_turn", false), (refused.GetProperty("code").GetString(), refused.GetProperty("accepted").GetBoolean()));
        }

        Assert.Equal(hash, (await CallAsync(north, "get_status")).GetProperty("seq").GetInt32());
        using var stranger = new HttpRequestMessage(HttpMethod.Get, $"api/campaigns/{campaign.CampaignId}/me");
        stranger.Headers.Authorization = new("Bearer", other.Seat("north-realm"));
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(stranger)).StatusCode);

        await CallAsync(north, "move_unit", Order("""{"tool": "move_unit", "arguments": {"unit_id": "north-army-1", "x": 3, "y": 2}}""")["arguments"]!.AsObject());
        await CallAsync(north, "attack", Order("""{"tool": "attack", "arguments": {"attacker_id": "north-army-1", "target_id": "south-army-1"}}""")["arguments"]!.AsObject());
        hash = (await CallAsync(north, "get_status")).GetProperty("seq").GetInt32();
        var notToMove = await CallAsync(north, "battle_order", Order("""{"tool": "battle_order", "arguments": {"action": "end"}}""")["arguments"]!.AsObject());
        Assert.Equal(("not_your_battle_move", false), (notToMove.GetProperty("code").GetString(), notToMove.GetProperty("accepted").GetBoolean()));
        foreach (var action in new[] { "undo", "accept" })
        {
            Assert.Equal("verb_not_allowed", (await CallAsync(south, "battle_order", new JsonObject { ["action"] = action })).GetProperty("code").GetString());
        }

        var strategic = await CallAsync(south, "set_tax", Tax["arguments"]!.AsObject());
        Assert.Equal("battle_open", strategic.GetProperty("code").GetString());
        Assert.Equal(hash, (await CallAsync(north, "get_status")).GetProperty("seq").GetInt32());
    }

    [Fact]
    public async Task The_tool_list_is_the_documented_one_no_tool_takes_a_raw_line_and_every_meta_verb_is_refused()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var campaign = await CreateAsync(http, factory.AdminToken, "example-tiny-duel", new Dictionary<string, string> { ["north-realm"] = "llm" });
        await using var north = await ConnectAsync(factory, campaign.Seat("north-realm"));
        var tools = (await north.ListToolsAsync(new ListToolsRequestParams(), None)).Tools;
        var documented = File.ReadAllLines(Path.Combine(HttpApiTests.GameData(), "..", "docs", "mcp-tools.md"))
            .SkipWhile(line => !line.StartsWith("| Tool |", StringComparison.Ordinal)).Skip(2)
            .TakeWhile(line => line.StartsWith("| `", StringComparison.Ordinal))
            .Select(line => line.Split('|')[1].Trim().Trim('`'));
        Assert.Equal(documented, tools.Select(tool => tool.Name));
        string[] raw = ["line", "command", "cmd", "raw", "script", "shell", "file", "path", "url", "code"];
        Assert.All(tools, tool => Assert.DoesNotContain(tool.InputSchema.GetProperty("properties").EnumerateObject(), property => raw.Contains(property.Name, StringComparer.OrdinalIgnoreCase)));

        string[] meta = ["save", "load", "quit", "observe", "observer-step", "take-control", "undo", "battle undo", "battle accept", "move north-army-1 3 2"];
        foreach (var verb in meta)
        {
            var refused = await CallAsync(north, "army_order", new JsonObject { ["verb"] = verb });
            Assert.Equal(("verb_not_allowed", verb), (refused.GetProperty("code").GetString(), refused.GetProperty("verb").GetString()));
        }

    }

    [Fact]
    public async Task One_request_id_sent_twice_produces_one_journal_entry()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var campaign = await CreateAsync(http, factory.AdminToken, "example-tiny-duel", new Dictionary<string, string> { ["north-realm"] = "llm" });
        await using var north = await ConnectAsync(factory, campaign.Seat("north-realm"));
        var arguments = Order("""{"tool": "set_tax", "arguments": {"rate": 20, "request_id": "once"}}""")["arguments"]!.AsObject();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CallAsync(north, "set_tax", arguments)));

        Assert.Single(answers.Select(answer => answer.GetRawText()).Distinct());
        Assert.All(answers, answer => Assert.True(answer.GetProperty("accepted").GetBoolean()));
        Assert.Single(Journal(factory, campaign.CampaignId), entry => entry["requestId"]?.GetValue<string>() == "once");
    }

    private static JsonObject Order(string json) => JsonNode.Parse(json)!.AsObject();

    private static readonly JsonObject Surrender = Order("""{"tool": "battle_order", "arguments": {"action": "surrender"}}""");

    private static string Action(JsonObject order) => order["arguments"]!["action"]!.GetValue<string>();

    private static JsonObject[] Battle(params string[] orders) => orders.Select(Order).ToArray();

    private static Line[] Rounds(int count) => Enumerable.Range(0, count).Select(turn => new Line(turn, [Tax])).ToArray();

    private static (string Tool, JsonObject Arguments)[] Orders() =>
    [
        ("move_unit", Order("""{"unit_id": "south-army-1", "x": 4, "y": 2}""")!.AsObject()),
        ("attack", Order("""{"attacker_id": "south-army-1", "target_id": "north-army-1"}""")!.AsObject()),
        ("army_order", Order("""{"verb": "disband-army", "arguments": {"army_id": "south-army-1"}}""")!.AsObject()),
        ("fleet_order", Order("""{"verb": "scuttle-fleet", "arguments": {"fleet_id": "none"}}""")!.AsObject()),
        ("supply_order", Order("""{"verb": "transfer-money", "arguments": {"unit_id": "south-army-1", "amount": 1}}""")!.AsObject()),
        ("city_order", Order("""{"verb": "order-city", "arguments": {"city_id": "south-capital", "order_id": "fortify", "points": 1}}""")!.AsObject()),
        ("recruitment_order", Order("""{"verb": "disband-slot", "arguments": {"slot": 0}}""")!.AsObject()),
        ("diplomacy_order", Order("""{"verb": "declare-war", "arguments": {"nation_id": "north-realm"}}""")!.AsObject()),
        ("set_tax", Order("""{"rate": 20}""")!.AsObject()),
        ("end_turn", Order("""{}""")!.AsObject()),
        ("battle_order", Order("""{"action": "show"}""")!.AsObject()),
    ];

    private static JsonObject Args(params (string Name, JsonNode? Value)[] pairs)
    {
        var arguments = new JsonObject();
        foreach (var (name, value) in pairs)
        {
            arguments[name] = value;
        }

        return arguments;
    }

    private static async Task<Campaign> CreateAsync(HttpClient http, string admin, string scenario, IReadOnlyDictionary<string, string> seats, ulong seed = Seed)
    {
        var json = await http.PostJsonAsync(
            "api/admin/campaigns",
            admin,
            new { scenarioId = scenario, seats, battles = "tactical", llmTurnTimeoutSeconds = (int?)null, seed });
        var tokens = json.GetProperty("seatTokens");
        return new Campaign(
            json.GetProperty("campaign").GetProperty("campaignId").GetString()!,
            tokens.EnumerateObject().ToDictionary(pair => pair.Name, pair => pair.Value.GetString()!, StringComparer.Ordinal));
    }

    private static async Task<Campaign> ItalyAsync(HttpClient http, string admin) =>
        await CreateAsync(
            http, admin, "italy-500bc",
            new Dictionary<string, string> { ["rome"] = "llm", ["etruria"] = "llm", ["samnites"] = "llm", ["veneti"] = "human" });

    private static Task PlayItalyAsync(ServerFactory factory, Campaign campaign) =>
        Task.WhenAll(campaign.Seats.Select(async pair =>
        {
            await using var seat = await ConnectAsync(factory, pair.Value);
            await PlayAsync(seat, Rounds(3));
        }));

    private static readonly Lazy<GameDataRepository> Repository = new(() => GameDataRepository.Load(HttpApiTests.GameData()));

    private static GameDataRepository GameData() => Repository.Value;

    private static GameSession Direct(string scenario, IReadOnlyDictionary<string, string> seats, ulong seed)
    {
        var resolved = GameData().Resolve(scenario);
        var external = resolved.Scenario.Seats.Select(seat => seats.ContainsKey(seat.Nation) ? seat with { Control = SeatControl.Human } : seat with { Control = SeatControl.Ai });
        return new GameSession(
            resolved.World,
            resolved.Ruleset,
            resolved.Scenario with { Seats = ValueList.From(external) },
            seedOverride: seed,
            humanSeatNationId: seats.Count == 1 ? seats.Keys.Single() : null,
            humanBattles: HumanBattleMode.Tactical);
    }

    private static JsonNode[] Journal(ServerFactory factory, string campaignId) =>
        File.ReadAllLines(Path.Combine(factory.DataDirectory, "campaigns", campaignId, "journal.jsonl")).Select(line => JsonNode.Parse(line)!).ToArray();

    private static string WithoutTime(JsonNode entry)
    {
        entry.AsObject().Remove("timeUtc");
        return entry.ToJsonString();
    }

    private static async Task<JsonElement> CallAsync(McpClient client, string tool, JsonObject? arguments = null)
    {
        var given = new Dictionary<string, object?>();
        foreach (var (name, value) in arguments ?? new JsonObject())
        {
            given[name] = value?.DeepClone();
        }

        var element = (await client.CallToolAsync(tool, given, null, null, None)).StructuredContent!.Value;
        return element;
    }

    private static async Task<McpClient> ConnectAsync(ServerFactory factory, string token)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri("http://localhost/mcp"),
                AdditionalHeaders = new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = "Bearer " + token },
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            new HttpClient(factory.Server.CreateHandler(), disposeHandler: false),
            loggerFactory: null,
            ownsHttpClient: false);
        return await McpClient.CreateAsync(transport, new McpClientOptions(), null, None);
    }

    private static async Task PlayAsync(McpClient client, IReadOnlyList<Line> script, JsonObject[]? battle = null)
    {
        var round = -1;
        var next = 0;
        var ended = false;
        var fought = 0;
        while (true)
        {
            var status = await CallAsync(client, "get_status");
            var me = status.GetProperty("you").GetProperty("nationId").GetString();
            if (status.GetProperty("isGameOver").GetBoolean() || status.GetProperty("seats").EnumerateArray().Any(seat => seat.GetProperty("nationId").GetString() == me && seat.GetProperty("fallen").GetBoolean()))
            {
                return;
            }

            var turn = status.GetProperty("calendar").GetProperty("turnIndex").GetInt32();
            var last = script.Where(entry => entry.Turn is not null).Select(entry => entry.Turn!.Value).DefaultIfEmpty(int.MaxValue).Max();
            var line = script.FirstOrDefault(entry => entry.Turn == turn);
            var done = line is null || turn > last || (turn == last && ended && round == turn);
            if (done && !status.GetProperty("battleOpen").GetBoolean())
            {
                return;
            }

            if (status.GetProperty("battleOpen").GetBoolean())
            {
                var board = await CallAsync(client, "get_battle");
                if (board.GetProperty("open").GetBoolean() && board.GetProperty("sideToMove").GetString() == me)
                {
                    var rest = battle is null || fought >= battle.Length ? [] : battle[fought..];
                    var orders = rest.Length == 0 ? [Surrender] : rest.TakeWhile(candidate => Action(candidate) != "end").Concat(rest.Where(candidate => Action(candidate) == "end").Take(1)).ToArray();
                    fought += orders.Length;
                    foreach (var step in orders)
                    {
                        await Task.Delay(120);
                        await CallAsync(client, step["tool"]!.GetValue<string>(), step["arguments"]!.AsObject());
                    }
                }
                else
                {
                    await CallAsync(client, "await_turn", new JsonObject { ["seconds"] = done ? 2 : 55 });
                }

                continue;
            }

            if (status.GetProperty("activeNationId").GetString() != me)
            {
                await CallAsync(client, "await_turn", new JsonObject { ["seconds"] = done ? 2 : 55 });
                continue;
            }

            if (round != turn)
            {
                round = turn;
                next = 0;
                ended = false;
            }

            if (next >= line!.Orders.Length)
            {
                if (ended)
                {
                    await Task.Delay(500);
                    continue;
                }

                await CallAsync(client, "end_turn", new JsonObject { ["request_id"] = $"{me}-{turn}:end" });
                ended = true;
                continue;
            }

            var order = line.Orders[next];
            var arguments = order["arguments"]?.AsObject() ?? new JsonObject();
            arguments["request_id"] = $"{me}-{turn}:{next}";
            next++;
            await Task.Delay(120);
            await CallAsync(client, order["tool"]!.GetValue<string>(), arguments);
        }
    }

    private sealed record Line(int? Turn, JsonObject[] Orders);

    private sealed record Campaign(string CampaignId, IReadOnlyDictionary<string, string> Seats)
    {
        public string Seat(string nation) => Seats[nation];
    }
}
