using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using IC2.Host;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Authority;
using IC2.Host.Orchestration;
using ModelContextProtocol.Server;

namespace IC2.Server.Mcp;

public sealed record NationListView(IReadOnlyList<NationRow> Nations);

public sealed record ArmyListView(IReadOnlyList<ArmyRow> Armies);

public sealed record FleetListView(IReadOnlyList<FleetRow> Fleets);

public sealed record CityListView(IReadOnlyList<CityRow> Cities, int Seq, string? Columns, IReadOnlyList<string>? Rows);

public sealed record AwaitTurnView(string State);

public static class McpTools
{
    public const string InvalidArguments = OrderCodes.InvalidArguments;

    private const string RequestIdDescription = "A key you make up and use once. Sending the same key again returns the first answer and changes nothing.";

    private const string WhereTheArgumentsAre = " get_rules with topic orders lists each verb's arguments.";

    private static readonly (JsonObject Properties, string[] Required) None = new(new JsonObject(), []);

    private static readonly JsonObject RequestIdSchema = Schema.Text(RequestIdDescription, nullable: true);

    private static readonly (JsonObject Properties, string[] Required) Nation =
        Args(("nation", Schema.Text("A nation id from list_nations. Omit it for every nation."), false));

    public static McpServerTool[] All(GameHost host) =>
    [
        Read(host, "get_status", "Your nation's status: the date, the active nation, every seat's state, your treasury, unity, tax and force counts, and the decisions waiting for you. Call it first; it always answers.", None, typeof(CampaignStatusView), call => call.Host.Status(call.Token)),
        Read(host, "get_map", "A window of the map as ASCII terrain rows, with a legend and the city, army and fleet markers inside the window. At most 80 by 50 tiles.",
            Args(("x", Schema.Number("The window's left edge.", 0), false), ("y", Schema.Number("The window's top edge.", 0), false), ("w", Schema.Number("The window's width in tiles.", 1, ReadViews.MaximumMapWidth), false), ("h", Schema.Number("The window's height in tiles.", 1, ReadViews.MaximumMapHeight), false)),
            typeof(MapView), call => call.Host.Map(call.Token, call.NeedNumber("x"), call.NeedNumber("y"), call.NeedNumber("w", 1, ReadViews.MaximumMapWidth), call.NeedNumber("h", 1, ReadViews.MaximumMapHeight))),
        Read(host, "list_nations", "Every nation: its cities, armies, fleets, treasury and unity, and its relation to you.", None, typeof(NationListView), call => new NationListView(call.Host.Nations(call.Token))),
        Read(host, "list_armies", "Armies with position, moves, morale, troops, units, supply, money, and their strength now in the field and against a city.", Nation, typeof(ArmyListView), call => new ArmyListView(call.Host.Armies(call.Token, call.Text("nation")))),
        Read(host, "list_fleets", "Fleets with position, moves, ships, condition, supply and money.", Nation, typeof(FleetListView), call => new FleetListView(call.Host.Fleets(call.Token, call.Text("nation")))),
        Read(host, "list_cities", "Cities with owner, position, population, fortification, supply, loyalty and garrison size. The whole list is long: compact gives one line per city, with its defence strength against you, and the other arguments narrow the list. get_city gives one city in full.",
            Args(
                ("nation", Schema.Text("A nation id from list_nations. Omit it for every nation."), false),
                ("compact", Schema.Flag("Give rows of comma-separated values, named by columns, in place of cities."), false),
                ("near", Schema.Text("An army, fleet or city id: only cities at most within tiles from it."), false),
                ("within", Schema.Number("The distance for near, in tiles.", 0), false),
                ("changed_since_seq", Schema.Number("Only cities that changed after this seq; pass back seq. A change of supply alone does not count.", 0), false)),
            typeof(CityListView), Cities),
        Read(host, "get_nation", "One nation's balance sheet: income, upkeep, debt limit, relations, mercenaries, and training slots with their city, whether they are ready, and the army there that would take the unit.", Args(("nation", Schema.Text("A nation id from list_nations."), true), ("include_mercenaries", Schema.Flag("False leaves the mercenaries for hire out; they are most of the answer."), false)), typeof(NationView),
            call =>
            {
                var nation = call.Host.Nation(call.Token, call.Need("nation")) ?? throw new ToolRefusal("unknown_nation", "No nation has that id.");
                return call.Flag("include_mercenaries", fallback: true) ? nation : nation with { Mercenaries = [] };
            }),
        Read(host, "get_city", "One city: its garrison units, training queue, coastal flag, fortification and defence strength against you.", Id("city_id", "A city id from list_cities."), typeof(CityView),
            call => call.Host.City(call.Token, call.Need("city_id")) ?? throw new ToolRefusal("unknown_city", "No city has that id.")),
        Read(host, "get_force", "One army or fleet: its units, position and moves left; for an army also its strength in the field and against a city.", Id("unit_id", "An army or fleet id."), typeof(ForceView),
            call => call.Host.Force(call.Token, call.Need("unit_id")) ?? throw new ToolRefusal("unknown_force", "No army or fleet has that id.")),
        Read(host, "get_events", "Events that involve your nation since a seq, then the latest news. Pass back nextSeq.", Args(("since_seq", Schema.Number("Return events after this seq.", 0), false), ("include_news", Schema.Flag("False leaves out the list of latest news, which since_seq does not filter; news after since_seq is among the events either way."), false)), typeof(EventsView),
            call => call.Host.Events(call.Token, call.Number("since_seq") ?? 0, call.Flag("include_news", fallback: true))),
        Read(host, "get_turn_digest", "What happened between your last end of turn and this turn: treasury, unity, cities that changed hands, battles you were in, your armies and fleets that changed, relations, training slots that are ready, and the news. It stays the same during your turn.",
            None, typeof(TurnDigestView), call => call.Host.TurnDigest(call.Token) ?? throw new ToolRefusal("no_digest", "The host has no record of your last end of turn. The next turn has a digest.")),
        Read(host, "get_my_orders", "The orders you gave, as the host recorded them. With request_id: whether that order was executed, and its result; an empty list means the host has no record of it. Without arguments: the orders of your current turn.",
            Args(("request_id", Schema.Text("Only the orders with this key."), false), ("since_seq", Schema.Number("Only orders after this seq.", 0), false)), typeof(SubmittedOrdersView),
            call =>
            {
                call.Only("request_id", "since_seq");
                return call.Host.SubmittedOrders(call.Token, call.Number("since_seq"), call.Text("request_id"));
            }),
        Read(host, "get_rules", "The how-to-play text, the reference of every order with its arguments, and the facts of this campaign's ruleset. The facts are the authority for any number.",
            Args(("topic", Schema.Text("all (the default), how-to-play, orders, facts, or a how-to-play section title.", nullable: true), false)), typeof(RulesView), call => call.Host.Rules(call.Token, call.Text("topic"))),
        new SeatTool(host, "await_turn", "Waits until it is your turn, or your side's move in an open battle, and returns active; returns timeout when the time is up. get_status answers without waiting.",
            Access.Read, Args(("seconds", Schema.Number("How long to wait, at most 55.", 1, 55), false)), typeof(AwaitTurnView), AwaitTurn),
        Read(host, "get_battle", "The open battle: the board as rows, each unit with its slot, side, type, troops, moves and cell, which side is to move, and whether placement is still on. While it is open, every order tool except battle_order is refused battle_open.",
            None, typeof(BattleView), call => call.Host.Battle(call.Token)),
        Plan(host, "plan_moves", "The tiles a unit can reach this turn and what each move costs. It answers only in your own turn.", Args(("unit_id", Schema.Text("One of your armies or fleets."), true), ("compact", Schema.Flag("Give rows of the form y: x/cost x/cost in place of tiles."), false)), typeof(PlanResult<MovesView>), call => call.Host.Moves(call.Token, call.Need("unit_id"), call.Flag("compact"))),
        Plan(host, "check_attack", "For one of your armies or fleets: every target, whether attacking it is legal or why not, both strengths, and whether war would follow. It answers only in your own turn.", Id("attacker_id", "One of your armies or fleets."), typeof(PlanResult<AttackOptionsView>), call => call.Host.CheckAttack(call.Token, call.Need("attacker_id"))),
        Plan(host, "get_city_orders", "For one of your cities: the fortify, recruit and ship quotes with their refusal reasons, and the training queue.", Id("city_id", "One of your cities."), typeof(PlanResult<CityOrdersView>), call => call.Host.CityOrders(call.Token, call.Need("city_id"))),
        Plan(host, "preview_tax", "The income one tax rate would bring.", Args(("rate", Schema.Number("A tax rate in percent.", 0), true)), typeof(PlanResult<TaxPreviewView>), call => call.Host.TaxPreview(call.Token, call.NeedNumber("rate"))),
        Act(host, "move_unit", "Move an army or fleet to a tile this turn. The order takes effect at once and cannot be undone.",
            Args(("unit_id", Schema.Text("One of your armies or fleets."), true), ("x", Schema.Number("The tile's column.", 0), true), ("y", Schema.Number("The tile's row.", 0), true), ("request_id", RequestIdSchema, false)), Move),
        Act(host, "attack", "Attack with an army or fleet. An army attacks an army or besieges a city; a fleet attacks a fleet. Attacking a nation at peace declares war.",
            Args(("attacker_id", Schema.Text("One of your armies or fleets."), true), ("target_id", Schema.Text("An army, fleet or city id."), true), ("request_id", RequestIdSchema, false)), Attack),
        Act(host, "army_order", "Join, split, transfer, rename or disband armies and units." + WhereTheArgumentsAre,
            "join-armies", "split-army", "disband-army", "army-transfer", "join-units", "split-unit", "rename-unit", "disband-unit"),
        Act(host, "fleet_order", "Embark, disembark, join, split, transfer, repair or scuttle fleets." + WhereTheArgumentsAre,
            "embark-army", "disembark-army", "join-fleets", "split-fleet", "fleet-transfer", "repair-fleet", "scuttle-fleet"),
        Act(host, "supply_order", "Buy supply for an army or fleet, or move money between the treasury, armies and fleets." + WhereTheArgumentsAre,
            "buy", "buy-fleet-supply", "transfer-money"),
        Act(host, "city_order", "Fortify a city, order a fleet, or recruit a standing unit." + WhereTheArgumentsAre,
            "order-city", "order-fleet", "recruit-standing"),
        Act(host, "recruitment_order", "Mobilize a trained slot, hire mercenaries, or disband a recruitment slot." + WhereTheArgumentsAre,
            "mobilize", "hire-mercenary", "disband-slot"),
        Act(host, "diplomacy_order", "Declare war, make peace, propose an alliance or trade, answer an offer, or answer a peace treaty." + WhereTheArgumentsAre,
            "declare-war", "make-peace", "propose-alliance", "propose-trade", "accept-offer", "decline-offer", "peace-yes", "peace-no"),
        Act(host, "set_tax", "Set your tax rate in percent. A high rate costs unity.",
            Args(("rate", Schema.Number("The tax rate in percent.", 0), true), ("request_id", RequestIdSchema, false)),
            call =>
            {
                call.Only("rate", "request_id");
                return ("set-tax", new JsonObject { ["rate"] = call.NeedNumber("rate") });
            }),
        Act(host, "end_turn", "End your turn. The other nations then move.", Args(("request_id", RequestIdSchema, false)),
            call =>
            {
                call.Only("request_id");
                return ("end", null);
            }),
        new SeatTool(host, "battle_order", "Give one board order in the open battle: show, place, move, attack, shoot, clear, end, general_on, general_off or surrender, which gives up at once. Only the side to move may. Attack sets a target; end resolves the fighting of the half-round.",
            Access.Act,
            Args(
                ("action", Schema.OneOf("The board order.", [.. BattleGateway.Actions]), true),
                ("unit", Schema.Number("The slot of your unit, as get_battle lists slots.", 0), false),
                ("x", Schema.Number("The target column.", 0), false),
                ("y", Schema.Number("The target row.", 0), false),
                ("enemy", Schema.Number("The slot of the enemy unit.", 0), false),
                ("request_id", RequestIdSchema, false)),
            typeof(OrderOutcome), BattleOrder),
    ];

    private static (JsonObject Properties, string[] Required) Args(params (string Name, JsonObject Schema, bool Required)[] arguments) => Schema.Args(arguments);

    private static (JsonObject Properties, string[] Required) Id(string name, string description) => Args((name, Schema.Text(description), true));

    private static SeatTool Read(GameHost host, string name, string description, (JsonObject Properties, string[] Required) input, Type result, Func<ToolCall, object?> call) =>
        new(host, name, description, Access.Read, input, result, (toolCall, _) => ValueTask.FromResult(call(toolCall)));

    private static SeatTool Plan(GameHost host, string name, string description, (JsonObject Properties, string[] Required) input, Type result, Func<ToolCall, object?> call) =>
        new(host, name, description, Access.Plan, input, result, (toolCall, _) =>
        {
            toolCall.Only(input.Properties.Select(property => property.Key).ToArray());
            return ValueTask.FromResult(call(toolCall));
        });

    private static SeatTool Act(GameHost host, string name, string description, (JsonObject Properties, string[] Required) input, Func<ToolCall, (string Verb, JsonObject? Arguments)> order) =>
        new(host, name, description, Access.Act, input, typeof(OrderOutcome), async (call, cancellationToken) =>
        {
            string? requestId = null;
            string? verb = null;
            try
            {
                requestId = call.Text("request_id");
                verb = call.Text("verb");
                (verb, var arguments) = order(call);
                return await call.Host.SubmitOrderAsync(call.Token, verb, arguments, requestId, cancellationToken);
            }
            catch (ToolRefusal refusal)
            {
                // The first call may have removed the unit that the same call names again: the key still has its first answer.
                return (string.IsNullOrWhiteSpace(requestId) ? null : call.Host.ExecutedOrder(call.Token, requestId))
                    ?? new OrderOutcome(false, verb, refusal.Code, refusal.Message, [], [], 0, null, requestId);
            }
        });

    private static SeatTool Act(GameHost host, string name, string description, params string[] verbs) =>
        Act(
            host, name, description,
            Args(
                ("verb", Schema.OneOf("The order's verb." + WhereTheArgumentsAre, verbs), true),
                ("arguments", Schema.Object("The order's arguments, keyed by name."), false),
                ("request_id", RequestIdSchema, false)),
            Order(verbs));

    private static CityListView Cities(ToolCall call)
    {
        call.Only("nation", "compact", "near", "within", "changed_since_seq");
        var near = call.Text("near");
        var within = call.Number("within");
        if (near is null != within is null)
        {
            throw new ToolRefusal(InvalidArguments, "'near' and 'within' come together.");
        }

        var table = call.Host.CityTable(
            call.Token, new CityQuery(call.Text("nation"), call.Flag("compact"), near, within ?? 0, call.Number("changed_since_seq")));
        return new CityListView(table.Cities, table.Seq, table.Columns, table.Rows);
    }

    private static async ValueTask<object?> AwaitTurn(ToolCall call, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(call.NeedNumber("seconds", 1, 55));
        call.Only("seconds");
        while (true)
        {
            var status = call.Host.Status(call.Token);
            if (status.IsGameOver)
            {
                return new AwaitTurnView("game_over");
            }

            var turns = call.Host.Turns(status.CampaignId);
            var seat = turns.Seats.Single(seat => seat.NationId == status.You.NationId);
            if (seat.Phase == SeatPhase.Fallen)
            {
                return new AwaitTurnView("fallen");
            }

            if (seat.Phase == SeatPhase.InBattle || (seat.Phase == SeatPhase.Active && !status.BattleOpen && !turns.IsPaused))
            {
                return new AwaitTurnView("active");
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                return new AwaitTurnView("timeout");
            }

            await Task.Delay(250, cancellationToken);
        }
    }

    private static async ValueTask<object?> BattleOrder(ToolCall call, CancellationToken cancellationToken)
    {
        string? requestId = null;
        try
        {
            call.Only("action", "unit", "x", "y", "enemy", "request_id");
            requestId = call.Text("request_id");
            var arguments = new JsonObject();
            foreach (var name in new[] { "unit", "x", "y", "enemy" })
            {
                if (call.Number(name) is { } number)
                {
                    arguments[name] = number;
                }
            }

            return await call.Host.SubmitBattleOrderAsync(call.Token, call.Need("action"), arguments.Count == 0 ? null : arguments, requestId, cancellationToken);
        }
        catch (ToolRefusal refusal)
        {
            return new OrderOutcome(false, "battle", refusal.Code, refusal.Message, [], [], 0, null, requestId);
        }
    }

    private static (string, JsonObject?) Move(ToolCall call)
    {
        call.Only("unit_id", "x", "y", "request_id");
        var unit = call.Need("unit_id");
        var fleet = Force(call, unit) == "fleet";
        return (fleet ? "move-fleet" : "move", new JsonObject { [fleet ? "fleet_id" : "army_id"] = unit, ["x"] = call.NeedNumber("x"), ["y"] = call.NeedNumber("y") });
    }

    private static (string, JsonObject?) Attack(ToolCall call)
    {
        call.Only("attacker_id", "target_id", "request_id");
        var attacker = call.Need("attacker_id");
        var target = call.Need("target_id");
        var targetKind = call.Host.Force(call.Token, target)?.Kind
            ?? (call.Host.City(call.Token, target) is null ? null : "city")
            ?? throw new ToolRefusal(InvalidArguments, $"No army, fleet or city has the id '{target}'.");
        return (Force(call, attacker), targetKind) switch
        {
            ("army", "army") => ("attack-army", new JsonObject { ["army_id"] = attacker, ["target_army_id"] = target }),
            ("army", "city") => ("besiege-city", new JsonObject { ["army_id"] = attacker, ["city_id"] = target }),
            ("fleet", "fleet") => ("attack-fleet", new JsonObject { ["fleet_id"] = attacker, ["target_fleet_id"] = target }),
            _ => throw new ToolRefusal(InvalidArguments, "An army attacks an army or besieges a city; a fleet attacks a fleet."),
        };
    }

    private static string? Force(ToolCall call, string id) =>
        call.Host.Force(call.Token, id)?.Kind ?? throw new ToolRefusal(InvalidArguments, $"No army or fleet has the id '{id}'.");

    private static Func<ToolCall, (string Verb, JsonObject? Arguments)> Order(params string[] verbs) => call =>
    {
        call.Only("verb", "arguments", "request_id");
        var verb = call.Need("verb");
        var arguments = call.Object("arguments") ?? [];
        if (!verbs.Contains(verb, StringComparer.Ordinal))
        {
            throw new ToolRefusal(OrderCodes.VerbNotAllowed, $"'{verb}' is not a verb of this order.");
        }

        Check(verb, arguments);
        return (verb, arguments);
    };

    private static void Check(string verb, JsonObject arguments)
    {
        var shapes = OrderGateway.Shapes[verb];
        var problems = new List<string>();
        foreach (var shape in shapes.Where(shape => Present(arguments, shape.Name)))
        {
            var valid = shape.Kind switch
            {
                "id" => IsText(arguments[shape.Name], out _),
                "text" => IsText(arguments[shape.Name], out var text) && text.Length >= 1 && text.Length <= shape.Maximum,
                "number" => IsWhole(arguments[shape.Name], out var whole) && whole >= shape.Minimum && whole <= shape.Maximum,
                "indexes" => arguments[shape.Name] is JsonArray list && list.Count >= shape.Minimum && list.All(item => IsWhole(item, out _)),
                "unit_steps" => arguments[shape.Name] is JsonArray steps && steps.Count >= shape.Minimum && steps.All(item => IsText(item, out _)),
                _ => true,
            };
            if (!valid)
            {
                problems.Add($"'{shape.Name}' must be {Describe(shape.Kind)}");
            }
        }

        problems.AddRange(shapes.Where(shape => shape.Required && !Present(arguments, shape.Name)).Select(shape => $"'{shape.Name}' is missing"));

        var unknown = arguments.Select(pair => pair.Key).Where(name => shapes.All(shape => shape.Name != name)).ToArray();
        if (unknown.Length > 0)
        {
            problems.Add($"'{string.Join("', '", unknown)}' is not an argument of {verb}");
        }

        foreach (var group in shapes.Select(shape => shape.OneOf).OfType<string>().Distinct())
        {
            var members = shapes.Where(shape => shape.OneOf == group).ToArray();
            if (members.Count(shape => Present(arguments, shape.Name)) != 1)
            {
                problems.Add($"exactly one of {string.Join(", ", members.Select(shape => "'" + shape.Name + "'"))} is required");
            }
        }

        foreach (var group in shapes.Select(shape => shape.Paired).OfType<string>().Distinct())
        {
            var members = shapes.Where(shape => shape.Paired == group).ToArray();
            var given = members.Count(shape => Present(arguments, shape.Name));
            if (given > 0 && given < members.Length)
            {
                problems.Add($"'{string.Join("', '", members.Select(shape => shape.Name))}' come together");
            }
        }

        if (problems.Count > 0)
        {
            throw new ToolRefusal(InvalidArguments, $"{verb}: {string.Join("; ", problems)}. {verb} takes: {string.Join("; ", shapes.Select(Describe))}.");
        }
    }

    private static bool Present(JsonObject arguments, string name) => arguments.TryGetPropertyValue(name, out var value) && value is not null;

    private static bool IsText(JsonNode? node, [NotNullWhen(true)] out string? text)
    {
        text = node is JsonValue value && value.TryGetValue(out string? read) ? read : null;
        return text is not null;
    }

    private static bool IsWhole(JsonNode? node, out int whole)
    {
        whole = 0;
        return (node is JsonValue value && value.TryGetValue(out whole)) || (IsText(node, out var digits) && int.TryParse(digits, out whole));
    }

    private static string Describe(OrderShape shape) =>
        $"{shape.Name} ({Describe(shape.Kind)}{(shape.Required ? "" : ", optional")}{(shape.OneOf is null ? "" : ", one of its group")}{(shape.Paired is null ? "" : ", with its pair")})";

    private static string Describe(string kind) => kind switch
    {
        "id" => "an id",
        "number" => "a whole number",
        "indexes" => "a list of whole numbers",
        "unit_steps" => "a list of unit steps such as \"a0:b\"",
        _ => "a short line of text",
    };
}
