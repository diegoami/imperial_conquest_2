using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IC2.Engine.Serialization;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Rules;
using IC2.Server.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace IC2.Server.Tests.Mcp;

public sealed class McpProtocolTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly string[] Tools =
    [
        "get_status", "get_map", "list_nations", "list_armies", "list_fleets", "list_cities", "get_nation", "get_city", "get_force", "get_events",
        "get_turn_digest", "get_my_orders", "get_rules", "await_turn", "get_battle", "plan_moves", "check_attack", "get_city_orders", "preview_tax", "move_unit", "attack", "army_order",
        "fleet_order", "supply_order", "city_order", "recruitment_order", "diplomacy_order", "set_tax", "end_turn", "battle_order",
    ];

    private static readonly string[] VerbTools = ["army_order", "fleet_order", "supply_order", "city_order", "recruitment_order", "diplomacy_order"];

    private static readonly string[] Acts = ["move_unit", "attack", "army_order", "fleet_order", "supply_order", "city_order", "recruitment_order", "diplomacy_order", "set_tax", "end_turn", "battle_order"];

    [Fact]
    public async Task Initialize_tools_calls_and_resources_round_trip()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken, 7UL);
        await using var client = await ConnectAsync(factory, created.North, "2025-06-18");

        Assert.Equal(McpApi.ServerName, client.ServerInfo!.Name);
        Assert.NotNull(client.SessionId);
        var tools = (await client.ListToolsAsync(new ListToolsRequestParams(), None)).Tools;
        Assert.Equal(Tools, tools.Select(tool => tool.Name));

        var samples = new (string Name, Dictionary<string, object?>? Arguments, Type Result)[]
        {
            ("get_status", null, typeof(CampaignStatusView)),
            ("get_map", Args(("x", 2), ("y", 1), ("w", 4), ("h", 3)), typeof(MapView)),
            ("list_nations", null, typeof(NationListView)),
            ("list_armies", Args(("nation", "north-realm")), typeof(ArmyListView)),
            ("list_fleets", null, typeof(FleetListView)),
            ("list_cities", null, typeof(CityListView)),
            ("list_cities", Args(("compact", true), ("near", "north-army-1"), ("within", 3), ("changed_since_seq", 0)), typeof(CityListView)),
            ("get_turn_digest", null, typeof(TurnDigestView)),
            ("get_my_orders", null, typeof(SubmittedOrdersView)),
            ("get_nation", Args(("nation", "north-realm")), typeof(NationView)),
            ("get_city", Args(("city_id", "north-capital")), typeof(CityView)),
            ("get_force", Args(("unit_id", "north-army-1")), typeof(ForceView)),
            ("get_events", Args(("since_seq", 0)), typeof(EventsView)),
            ("get_rules", Args(("topic", "facts")), typeof(RulesView)),
            ("get_battle", null, typeof(BattleView)),
            ("await_turn", Args(("seconds", 1)), typeof(AwaitTurnView)),
            ("plan_moves", Args(("unit_id", "north-army-1")), typeof(PlanResult<MovesView>)),
            ("plan_moves", Args(("unit_id", "north-army-1"), ("compact", true)), typeof(PlanResult<MovesView>)),
            ("check_attack", Args(("attacker_id", "north-army-1")), typeof(PlanResult<AttackOptionsView>)),
            ("get_city_orders", Args(("city_id", "north-capital")), typeof(PlanResult<CityOrdersView>)),
            ("preview_tax", Args(("rate", 10)), typeof(PlanResult<TaxPreviewView>)),
            ("end_turn", Args(("request_id", "last")), typeof(OrderOutcome)),
        };

        await using var south = await ConnectAsync(factory, created.South, "2025-11-25");
        for (var index = 0; index < samples.Length; index++)
        {
            var (name, arguments, result) = samples[index];
            var call = await (index % 2 == 0 ? client : south).CallToolAsync(name, arguments, null, null, None);
            Assert.False(call.IsError ?? false, name + ": " + Text(call));
            AssertMatchesSchema(tools.Single(tool => tool.Name == name), call.StructuredContent!.Value, result);
        }

        foreach (var tool in tools)
        {
            Assert.Equal(JsonValueKind.Object, tool.InputSchema.ValueKind);
            Assert.True(tool.OutputSchema.HasValue, tool.Name);
            Assert.Equal(!Acts.Contains(tool.Name), tool.Annotations?.ReadOnlyHint);
            Assert.False(tool.Annotations?.OpenWorldHint);
        }

        var unknown = await Assert.ThrowsAsync<McpProtocolException>(() => client.CallToolAsync("no_such_tool", null, null, null, None).AsTask());
        Assert.Contains("Unknown tool", unknown.Message, StringComparison.OrdinalIgnoreCase);

        var bad = (await client.CallToolAsync("army_order", Args(("verb", "split-army"), ("request_id", "bad-1")), null, null, None)).StructuredContent!.Value.Deserialize<OrderOutcome>(McpJson.Options)!;
        Assert.Equal(("invalid_arguments", "split-army", false), (bad.Code, bad.Verb, bad.Accepted));
        Assert.Contains("army_id", bad.Message, StringComparison.Ordinal);
        Assert.Contains("new_army_id", bad.Message, StringComparison.Ordinal);
        Assert.Contains("unit_indexes", bad.Message, StringComparison.Ordinal);
        Assert.Contains("supply_tons", bad.Message, StringComparison.Ordinal);

        var wrong = await client.CallToolAsync("get_map", Args(("x", "abc"), ("foo", 1)), null, null, None);
        Assert.True(wrong.IsError);
        Assert.Equal("invalid_arguments", wrong.StructuredContent!.Value.GetProperty("code").GetString());

        var resources = (await client.ListResourcesAsync(new ListResourcesRequestParams(), None)).Resources;
        var root = "ic2://campaign/" + created.CampaignId + "/";
        Assert.Equal([root + "primer", root + "scenario", root + "map", root + "seat/north-realm/status"], resources.Select(resource => resource.Uri));

        Assert.Equal(Primer.Text, await ReadAsync(client, root + "primer"));
        var scenario = JsonNode.Parse(await ReadAsync(client, root + "scenario"))!;
        Assert.Equal("example-tiny-duel", scenario["scenarioId"]!.GetValue<string>());
        Assert.Equal(2, scenario["seats"]!.AsObject().Count);
        var map = JsonNode.Parse(await ReadAsync(client, root + "map"))!.Deserialize<MapView>(McpJson.Options)!;
        Assert.Equal((map.WorldWidth, map.WorldHeight), (map.Rows[0].Length, map.Rows.Count));
        Assert.Empty(map.Markers);
        var status = JsonNode.Parse(await ReadAsync(client, root + "seat/north-realm/status"))!;
        Assert.Equal("north-realm", status["you"]!["nationId"]!.GetValue<string>());
        await Assert.ThrowsAsync<McpProtocolException>(() => ReadAsync(client, root + "seat/south-realm/status"));

        var session = await InitializeAsync(http, created.North);

        using var stream = new HttpRequestMessage(HttpMethod.Get, "http://localhost/mcp");
        stream.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", created.North);
        stream.Headers.Accept.ParseAdd("text/event-stream");
        stream.Headers.Add("Mcp-Session-Id", session);
        stream.Headers.Add("MCP-Protocol-Version", "2025-06-18");
        using var opened = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await http.SendAsync(stream, HttpCompletionOption.ResponseHeadersRead, opened.Token);
        Assert.True(response.StatusCode == HttpStatusCode.OK, (int)response.StatusCode + " " + response.ReasonPhrase);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_sandbox_exposes_no_raw_command_line_and_refuses_every_meta_verb()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken);
        await using var client = await ConnectAsync(factory, created.North);
        var tools = (await client.ListToolsAsync(new ListToolsRequestParams(), None)).Tools;

        var forbidden = new[] { "save", "load", "quit", "observe", "observer-step", "take-control", "undo", "battle undo", "battle accept", "move north-army-1 4 2", "end" };
        foreach (var verb in forbidden)
        {
            await AssertRefusedVerbAsync(client, "army_order", verb);
        }

        foreach (var name in VerbTools.Skip(1))
        {
            await AssertRefusedVerbAsync(client, name, "save");
            await AssertRefusedVerbAsync(client, name, forbidden[1]);
        }

        string[] raw = ["line", "command", "cmd", "raw", "script", "shell", "file", "path", "url", "code", "exec", "eval"];
        foreach (var tool in tools)
        {
            var names = tool.InputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray();
            Assert.False(names.Any(name => raw.Contains(name, StringComparer.OrdinalIgnoreCase)), tool.Name);
            Assert.False(raw.Contains(tool.Name, StringComparer.OrdinalIgnoreCase));
        }

        var documented = DocumentedTools();
        Assert.Equal(tools.Select(tool => tool.Name), documented.Select(row => row.Name));
        foreach (var tool in tools)
        {
            Assert.Equal(
                tool.InputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal),
                documented.Single(row => row.Name == tool.Name).Arguments.OrderBy(name => name, StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task A_bad_token_is_refused_before_mcp_and_a_seat_acts_only_in_its_turn()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken);

        foreach (var token in new string?[] { null, "not-a-token", "guess" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://localhost/mcp")
            {
                Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json"),
            };
            if (token is not null)
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", string.Join(",", response.Headers.WwwAuthenticate.Select(scheme => scheme.Scheme)));
        }

        using var admin = new HttpRequestMessage(HttpMethod.Post, "http://localhost/mcp")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json"),
        };
        admin.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", factory.AdminToken);
        using var forbidden = await http.SendAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var session = await InitializeAsync(http, created.North);
        using var hijack = new HttpRequestMessage(HttpMethod.Post, "http://localhost/mcp")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json"),
        };
        hijack.Headers.Authorization = new("Bearer", created.South);
        hijack.Headers.Accept.ParseAdd("application/json");
        hijack.Headers.Accept.ParseAdd("text/event-stream");
        hijack.Headers.Add("Mcp-Session-Id", session);
        hijack.Headers.Add("MCP-Protocol-Version", "2025-06-18");
        using var stranger = await http.SendAsync(hijack);
        Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);

        await using var north = await ConnectAsync(factory, created.North);
        await using var south = await ConnectAsync(factory, created.South);
        var early = await south.CallToolAsync("set_tax", Args(("rate", 10), ("request_id", "south-1")), null, null, None);
        Assert.Equal("not_your_turn", early.StructuredContent!.Value.GetProperty("code").GetString());

        Assert.True((await north.CallToolAsync("end_turn", Args(("request_id", "north-1")), null, null, None)).StructuredContent!.Value.GetProperty("accepted").GetBoolean());
        var now = await south.CallToolAsync("set_tax", Args(("rate", 10), ("request_id", "south-2")), null, null, None);
        Assert.True(now.StructuredContent!.Value.GetProperty("accepted").GetBoolean());

        var spectatorRead = await south.CallToolAsync("get_status", null, null, null, None);
        Assert.Equal("south-realm", spectatorRead.StructuredContent!.Value.GetProperty("you").GetProperty("nationId").GetString());

        await using var spectator = await ConnectAsync(factory, factory.SpectatorToken);
        var refused = await spectator.CallToolAsync("get_status", null, null, null, None);
        Assert.True(refused.IsError);
        Assert.Equal("forbidden", refused.StructuredContent!.Value.GetProperty("code").GetString());
        var resources = (await spectator.ListResourcesAsync(new ListResourcesRequestParams(), None)).Resources;
        Assert.Equal(3, resources.Count);
        Assert.DoesNotContain(resources, resource => resource.Uri.Contains("/seat/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_turn_played_through_the_tools_equals_the_in_process_host()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken, 42UL);
        await using var client = await ConnectAsync(factory, created.North);

        var plan = (await client.CallToolAsync("plan_moves", Args(("unit_id", "north-army-1")), null, null, None)).StructuredContent!.Value.Deserialize<PlanResult<MovesView>>(McpJson.Options)!;
        var before = (await client.CallToolAsync("get_force", Args(("unit_id", "north-army-1")), null, null, None)).StructuredContent!.Value.Deserialize<ForceView>(McpJson.Options)!;
        var target = plan.Value!.Tiles.Where(tile => tile.X != before.X || tile.Y != before.Y).OrderBy(tile => tile.Cost).ThenBy(tile => tile.Y).ThenBy(tile => tile.X).First();

        var move = (await client.CallToolAsync("move_unit", Args(("unit_id", "north-army-1"), ("x", target.X), ("y", target.Y), ("request_id", "move-1")), null, null, None)).StructuredContent!.Value.Deserialize<OrderOutcome>(McpJson.Options)!;
        var end = (await client.CallToolAsync("end_turn", Args(("request_id", "end-1")), null, null, None)).StructuredContent!.Value.Deserialize<OrderOutcome>(McpJson.Options)!;
        var after = (await client.CallToolAsync("get_force", Args(("unit_id", "north-army-1")), null, null, None)).StructuredContent!.Value.Deserialize<ForceView>(McpJson.Options)!;

        Assert.True(move.Accepted, move.Message);
        Assert.True(end.Accepted, end.Message);
        Assert.Equal((target.X, target.Y), (after.X, after.Y));

        var directory = Directory.CreateTempSubdirectory("ic2-t316-");
        try
        {
            var host = new GameHost(GameDataRepository.Load(HttpApiTests.GameData()), Path.Combine(directory.FullName, "host"));
            var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["north-realm"] = "north-seat-token-0123456789abcdef",
                ["south-realm"] = "south-seat-token-0123456789abcdef",
            };
            var info = await host.CreateCampaignAsync(
                new CampaignOptions("example-tiny-duel", 42UL, tokens.Keys.ToDictionary(nation => nation, _ => SeatKind.Llm, StringComparer.Ordinal)),
                tokens,
                None);
            var expected = new[]
            {
                await host.SubmitOrderAsync(tokens["north-realm"], "move", Json(("army_id", "north-army-1"), ("x", target.X), ("y", target.Y)), "move-1", None),
                await host.SubmitOrderAsync(tokens["north-realm"], "end", null, "end-1", None),
            };

            Assert.Equal(expected.Select(outcome => outcome.StateHash), [move.StateHash, end.StateHash]);
            Assert.Equal(
                Journal(Path.Combine(directory.FullName, "host", "campaigns", info.CampaignId, "journal.jsonl")),
                Journal(Path.Combine(factory.DataDirectory, "campaigns", created.CampaignId, "journal.jsonl")));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_attack_sent_again_after_its_target_is_gone_returns_the_first_answer()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken, 11UL);
        await using var north = await ConnectAsync(factory, created.North);
        Assert.True(Outcome(await north.CallToolAsync("move_unit", Args(("unit_id", "north-army-1"), ("x", 3), ("y", 2)), null, null, None)).Accepted);
        var attack = Args(("attacker_id", "north-army-1"), ("target_id", "south-army-1"), ("request_id", "strike"));

        var first = Outcome(await north.CallToolAsync("attack", attack, null, null, None));
        Assert.True(first.Accepted, first.Message);
        var ids = new[] { "north-army-1", "south-army-1" };
        var gone = 0;
        foreach (var id in ids)
        {
            gone += (await north.CallToolAsync("get_force", Args(("unit_id", id)), null, null, None)).IsError ?? false ? 1 : 0;
        }

        Assert.True(gone > 0, "the battle must remove an army for this test to mean anything");
        var again = Outcome(await north.CallToolAsync("attack", attack, null, null, None));
        Assert.Equal((true, first.Seq, first.StateHash, "strike"), (again.Accepted, again.Seq, again.StateHash, again.RequestId));

        var found = Result(await north.CallToolAsync("get_my_orders", Args(("request_id", "strike")), null, null, None)).GetProperty("orders");
        Assert.True(Assert.Single(found.EnumerateArray()).GetProperty("executed").GetBoolean());
        var other = Outcome(await north.CallToolAsync("attack", Args(("attacker_id", "nobody"), ("target_id", "south-capital"), ("request_id", "other")), null, null, None));
        Assert.Equal((false, "invalid_arguments"), (other.Accepted, other.Code));
    }

    [Fact]
    public async Task The_compact_reads_hold_what_the_full_ones_hold()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken, 7UL);
        await using var north = await ConnectAsync(factory, created.North);

        var full = Result(await north.CallToolAsync("list_cities", null, null, null, None));
        Assert.Equal(JsonValueKind.Null, full.GetProperty("rows").ValueKind);
        var compact = Result(await north.CallToolAsync("list_cities", Args(("compact", true)), null, null, None));
        var columns = compact.GetProperty("columns").GetString()!.Split(',');
        var rows = compact.GetProperty("rows").EnumerateArray().Select(row => columns.Zip(row.GetString()!.Split(',')).ToDictionary(pair => pair.First, pair => pair.Second)).ToArray();
        var cities = full.GetProperty("cities").EnumerateArray().ToArray();
        Assert.Equal(cities.Length, rows.Length);
        Assert.All(cities.Zip(rows), pair => Assert.All(
            columns.Except(["defenceStrength", "capital"]),
            column => Assert.Equal(pair.First.GetProperty(column).ToString(), pair.Second[column])));

        var tiles = Result(await north.CallToolAsync("plan_moves", Args(("unit_id", "north-army-1")), null, null, None)).GetProperty("value").GetProperty("tiles")
            .EnumerateArray().Select(tile => $"{tile.GetProperty("y")}: {tile.GetProperty("x")}/{tile.GetProperty("cost")}").Order(StringComparer.Ordinal);
        var lines = Result(await north.CallToolAsync("plan_moves", Args(("unit_id", "north-army-1"), ("compact", true)), null, null, None)).GetProperty("value").GetProperty("rows")
            .EnumerateArray().Select(row => row.GetString()!.Split(": ")).SelectMany(row => row[1].Split(' ').Select(tile => row[0] + ": " + tile)).Order(StringComparer.Ordinal);
        Assert.Equal(tiles, lines);

        Assert.Empty(Result(await north.CallToolAsync("list_cities", Args(("changed_since_seq", compact.GetProperty("seq").GetInt32())), null, null, None)).GetProperty("cities").EnumerateArray());
        foreach (var bad in new[] { Args(("near", "north-army-1")), Args(("near", "nowhere"), ("within", 2)), Args(("compact", "maybe")), Args(("changed", 1)) })
        {
            var refused = await north.CallToolAsync("list_cities", bad, null, null, None);
            Assert.True(refused.IsError);
            Assert.Equal("invalid_arguments", Result(refused).GetProperty("code").GetString());
        }

        var slim = Result(await north.CallToolAsync("get_nation", Args(("nation", "north-realm"), ("include_mercenaries", false)), null, null, None));
        Assert.Empty(slim.GetProperty("mercenaries").EnumerateArray());
        Assert.Equal("north-realm", slim.GetProperty("nation").GetProperty("id").GetString());
        Assert.False((await north.CallToolAsync("get_events", null, null, null, None)).IsError ?? false);
        Assert.Empty(Result(await north.CallToolAsync("get_events", Args(("include_news", false)), null, null, None)).GetProperty("news").EnumerateArray());
    }

    [Fact]
    public async Task Await_turn_returns_within_its_limit()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken);
        await using var north = await ConnectAsync(factory, created.North);
        await using var south = await ConnectAsync(factory, created.South);

        var clock = Stopwatch.StartNew();
        var waiting = await south.CallToolAsync("await_turn", Args(("seconds", 2)), null, null, None);
        Assert.Equal("timeout", waiting.StructuredContent!.Value.GetProperty("state").GetString());
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8));

        clock.Restart();
        var mine = await north.CallToolAsync("await_turn", Args(("seconds", 55)), null, null, None);
        Assert.Equal("active", mine.StructuredContent!.Value.GetProperty("state").GetString());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));

        var tooLong = await north.CallToolAsync("await_turn", Args(("seconds", 56)), null, null, None);
        Assert.Equal("invalid_arguments", tooLong.StructuredContent!.Value.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_battle_is_read_and_fought_through_the_tools()
    {
        using var factory = new ServerFactory();
        using var http = factory.CreateClient();
        var created = await CreateAsync(http, factory.AdminToken, 11UL, "tactical");
        await using var north = await ConnectAsync(factory, created.North);
        await using var south = await ConnectAsync(factory, created.South);
        var tools = (await north.ListToolsAsync(new ListToolsRequestParams(), None)).Tools;

        Assert.True(Outcome(await north.CallToolAsync("move_unit", Args(("unit_id", "north-army-1"), ("x", 3), ("y", 2)), null, null, None)).Accepted);
        var attack = Outcome(await north.CallToolAsync("attack", Args(("attacker_id", "north-army-1"), ("target_id", "south-army-1"), ("request_id", "open-1")), null, null, None));
        Assert.True(attack.Accepted, attack.Message);
        Assert.Contains("opened a battle", attack.Message, StringComparison.Ordinal);

        var board = Result(await north.CallToolAsync("get_battle", null, null, null, None));
        AssertMatchesSchema(tools.Single(tool => tool.Name == "get_battle"), board, typeof(BattleView));
        Assert.Equal(("south-realm", "south-realm"), (board.GetProperty("sideToMove").GetString(), board.GetProperty("placement").GetString()));
        Assert.Equal(2, board.GetProperty("units").GetArrayLength());
        Assert.Equal(12, board.GetProperty("height").GetInt32());

        Assert.Equal("not_your_battle_move", Outcome(await north.CallToolAsync("battle_order", Args(("action", "end")), null, null, None)).Code);
        Assert.Equal("battle_open", Outcome(await north.CallToolAsync("set_tax", Args(("rate", 20)), null, null, None)).Code);
        var waiting = await north.CallToolAsync("await_turn", Args(("seconds", 2)), null, null, None);
        Assert.Equal("timeout", waiting.StructuredContent!.Value.GetProperty("state").GetString());
        var moving = await south.CallToolAsync("await_turn", Args(("seconds", 10)), null, null, None);
        Assert.Equal("active", moving.StructuredContent!.Value.GetProperty("state").GetString());

        Assert.True(Outcome(await south.CallToolAsync("battle_order", Args(("action", "end"), ("request_id", "place-s")), null, null, None)).Accepted);
        Assert.Equal("not_your_battle_move", Outcome(await south.CallToolAsync("battle_order", Args(("action", "end")), null, null, None)).Code);
        var bad = Outcome(await north.CallToolAsync("battle_order", Args(("unit", 0)), null, null, None));
        Assert.Equal("invalid_arguments", bad.Code);
        Assert.Contains("action", bad.Message, StringComparison.Ordinal);
        Assert.Equal("verb_not_allowed", Outcome(await north.CallToolAsync("battle_order", Args(("action", "undo")), null, null, None)).Code);
        Assert.True(Outcome(await north.CallToolAsync("battle_order", Args(("action", "end"), ("request_id", "place-n")), null, null, None)).Accepted);
        var moved = Args(("action", "move"), ("unit", 0), ("x", 0), ("y", 4), ("request_id", "m1"));
        Assert.True(Outcome(await north.CallToolAsync("battle_order", moved, null, null, None)).Accepted);
        Assert.Equal("m1", Outcome(await north.CallToolAsync("battle_order", moved, null, null, None)).RequestId);

        using var admin = new HttpRequestMessage(HttpMethod.Get, $"api/admin/campaigns/{created.CampaignId}/battle");
        admin.Headers.Authorization = new("Bearer", factory.AdminToken);
        using var watched = JsonDocument.Parse(await (await http.SendAsync(admin)).Content.ReadAsStringAsync());
        Assert.True(watched.RootElement.GetProperty("open").GetBoolean());
        using var general = new HttpRequestMessage(HttpMethod.Post, $"api/admin/campaigns/{created.CampaignId}/battle/general")
        {
            Content = new StringContent("""{"nation":"south-realm"}""", Encoding.UTF8, "application/json"),
        };
        general.Headers.Authorization = new("Bearer", factory.AdminToken);
        using var switched = JsonDocument.Parse(await (await http.SendAsync(general)).Content.ReadAsStringAsync());
        Assert.Equal("not_your_battle_move", switched.RootElement.GetProperty("code").GetString());

        await using var spectator = await ConnectAsync(factory, factory.SpectatorToken);
        Assert.Equal("forbidden", (await spectator.CallToolAsync("get_battle", null, null, null, None)).StructuredContent!.Value.GetProperty("code").GetString());
    }

    private static JsonElement Result(CallToolResult result) => result.StructuredContent!.Value;

    private static OrderOutcome Outcome(CallToolResult result) => result.StructuredContent!.Value.Deserialize<OrderOutcome>(McpJson.Options)!;


    private static async Task AssertRefusedVerbAsync(McpClient client, string name, string verb)
    {
        var outcome = (await client.CallToolAsync(name, Args(("verb", verb)), null, null, None)).StructuredContent!.Value.Deserialize<OrderOutcome>(McpJson.Options)!;
        Assert.Equal(("verb_not_allowed", verb, false), (outcome.Code, outcome.Verb, outcome.Accepted));
    }

    private static void AssertMatchesSchema(Tool tool, JsonElement content, Type result)
    {
        var schema = tool.OutputSchema!.Value;
        var branch = schema.TryGetProperty("anyOf", out var anyOf)
            ? anyOf.EnumerateArray().First(option => !option.TryGetProperty("properties", out var properties) || !properties.TryGetProperty("code", out _))
            : schema;
        var properties = branch.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        var given = content.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(JsonValueKind.Object, content.ValueKind);
        Assert.Subset(given, branch.GetProperty("required").EnumerateArray().Select(name => name.GetString()!).ToHashSet(StringComparer.Ordinal));
        Assert.Subset(properties, given);

        var value = JsonSerializer.Deserialize(content.GetRawText(), result, McpJson.Options);
        Assert.NotNull(value);
        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(value, McpJson.Options), JsonNode.Parse(content.GetRawText())), tool.Name + ": " + content.GetRawText());
    }

    private static string[] Journal(string path) =>
        File.ReadAllLines(path).Select(line => JsonNode.Parse(line)!)
            .Select(node => new JsonObject
            {
                ["seq"] = node["seq"]?.DeepClone(),
                ["index"] = node["index"]?.DeepClone(),
                ["kind"] = node["kind"]?.DeepClone(),
                ["actor"] = node["actor"]?.DeepClone(),
                ["requestId"] = node["requestId"]?.DeepClone(),
                ["verb"] = node["verb"]?.DeepClone(),
                ["line"] = node["line"]?.DeepClone(),
                ["accepted"] = node["accepted"]?.DeepClone(),
                ["code"] = node["code"]?.DeepClone(),
                ["turnIndex"] = node["turnIndex"]?.DeepClone(),
                ["stateHash"] = node["stateHash"]?.DeepClone(),
            })
            .Select(node => node.ToJsonString(McpJson.Options))
            .ToArray();

    private static async Task<string> ReadAsync(McpClient client, string uri)
    {
        var result = await client.ReadResourceAsync(new ReadResourceRequestParams { Uri = uri }, None);
        return Assert.IsType<TextResourceContents>(Assert.Single(result.Contents)).Text;
    }

    private static async Task<McpClient> ConnectAsync(ServerFactory factory, string token, string? protocol = null)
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
        return await McpClient.CreateAsync(transport, new McpClientOptions { ProtocolVersion = protocol }, null, None);
    }

    private static async Task<string> InitializeAsync(HttpClient http, string token)
    {
        using var initialize = new HttpRequestMessage(HttpMethod.Post, "http://localhost/mcp")
        {
            Content = new StringContent(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"raw\",\"version\":\"1\"}}}",
                Encoding.UTF8,
                "application/json"),
        };
        initialize.Headers.Authorization = new("Bearer", token);
        initialize.Headers.Accept.ParseAdd("application/json");
        initialize.Headers.Accept.ParseAdd("text/event-stream");
        using var initialized = await http.SendAsync(initialize);
        Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        return Assert.Single(initialized.Headers.GetValues("Mcp-Session-Id"));
    }

    private static async Task<Created> CreateAsync(HttpClient http, string admin, ulong? seed = null, string battles = "instant")
    {
        var json = await http.PostJsonAsync(
            "api/admin/campaigns",
            admin,
            new
            {
                scenarioId = "example-tiny-duel",
                seats = new Dictionary<string, string> { ["north-realm"] = "llm", ["south-realm"] = "llm" },
                battles,
                llmTurnTimeoutSeconds = (int?)null,
                seed,
            });
        var tokens = json.GetProperty("seatTokens");
        return new Created(
            json.GetProperty("campaign").GetProperty("campaignId").GetString()!,
            tokens.GetProperty("north-realm").GetString()!,
            tokens.GetProperty("south-realm").GetString()!);
    }

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] pairs) =>
        pairs.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);

    private static JsonObject Json(params (string Name, JsonNode? Value)[] pairs)
    {
        var arguments = new JsonObject();
        foreach (var (name, value) in pairs)
        {
            arguments[name] = value;
        }

        return arguments;
    }

    private static string Text(CallToolResult result) => string.Join(" | ", result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    private static (string Name, string[] Arguments)[] DocumentedTools() =>
        File.ReadAllLines(Path.Combine(HttpApiTests.GameData(), "..", "docs", "mcp-tools.md"))
            .SkipWhile(line => !line.StartsWith("| Tool |", StringComparison.Ordinal))
            .Skip(2)
            .TakeWhile(line => line.StartsWith("| `", StringComparison.Ordinal))
            .Select(line => line.Split('|'))
            .Select(cells => (
                cells[1].Trim().Trim('`'),
                cells[2].Trim() == "none" ? [] : Regex.Matches(cells[2], "`([a-z_]+)`").Select(match => match.Groups[1].Value).ToArray()))
            .ToArray();

    private sealed record Created(string CampaignId, string North, string South);
}
