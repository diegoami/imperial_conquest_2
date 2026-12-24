using System.Reflection;
using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Host.Orders;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Orders;

public sealed class OrderGatewayTests
{
    private static readonly HashSet<string> AiOnlyKinds = new(StringComparer.Ordinal)
    {
        "diplomacy.ai-form-alliance",
        "diplomacy.ai-form-trade",
        "diplomacy.ai-swap-trade-partner",
        "armies.ai-absorb-army",
        "naval.ai-absorb-fleet",
    };

    public static readonly TheoryData<string> VerbsOutsideTheOrderSet = new()
    {
        "save", "load", "quit", "observe", "observer-step", "take-control", "undo", "battle",
        "battle place 1 1 2", "stauts", "MOVE", "move north-army-1 4 2", string.Empty,
    };

    [Theory]
    [MemberData(nameof(VerbsOutsideTheOrderSet))]
    public void A_verb_outside_the_order_set_is_refused_before_any_line_is_built(string verb)
    {
        var refusal = OrderGateway.TryBuild(verb, Args(("path", "C:\\tmp\\a.json"), ("army_id", "north-army-1")), out var line);

        Assert.Equal(OrderCodes.VerbNotAllowed, refusal?.Code);
        Assert.Equal(string.Empty, line);
    }

    [Fact]
    public void A_missing_verb_is_refused_before_any_line_is_built()
    {
        var refusal = OrderGateway.TryBuild(null, null, out var line);

        Assert.Equal(OrderCodes.VerbNotAllowed, refusal?.Code);
        Assert.Equal(string.Empty, line);
    }

    public static readonly TheoryData<string> UnsafeIds = new()
    {
        "x C:\\tmp\\a.json",
        "a\nb",
        "a\n",
        "a b",
        "../x",
        "a/b",
        "a;b",
        "ARMY",
        new string('a', 65),
        string.Empty,
        " save",
        "a=b",
        "a\t",
        "légo",
    };

    [Theory]
    [MemberData(nameof(UnsafeIds))]
    public void An_id_that_could_change_the_line_is_refused(string id)
    {
        var refusal = OrderGateway.TryBuild("move", Args(("army_id", id), ("x", 4), ("y", 2)), out var line);

        Assert.Equal(OrderCodes.InvalidArguments, refusal?.Code);
        Assert.Equal(string.Empty, line);
    }

    [Fact]
    public void Arguments_build_the_engine_line()
    {
        AssertLine("move north-army-1 4 2", "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", "2")));
        AssertLine("move-fleet north-fleet-1 0 5", "move-fleet", Args(("fleet_id", "north-fleet-1"), ("x", 0), ("y", 5)));
        AssertLine("attack-army north-army-1 south-army-1", "attack-army", Args(("army_id", "north-army-1"), ("target_army_id", "south-army-1")));
        AssertLine("attack-fleet north-fleet-1 south-fleet-1", "attack-fleet", Args(("fleet_id", "north-fleet-1"), ("target_fleet_id", "south-fleet-1")));
        AssertLine("besiege-city north-army-1 meridia", "besiege-city", Args(("army_id", "north-army-1"), ("city_id", "meridia")));
        AssertLine("buy north-army-1 portus 50", "buy", Args(("army_id", "north-army-1"), ("city_id", "portus"), ("tons", 50)));
        AssertLine("buy north-army-1 fleet north-fleet-1 50", "buy", Args(("army_id", "north-army-1"), ("fleet_id", "north-fleet-1"), ("tons", 50)));
        AssertLine("buy north-army-1 army north-army-2 50", "buy", Args(("army_id", "north-army-1"), ("provider_army_id", "north-army-2"), ("tons", 50)));
        AssertLine("buy-fleet-supply north-fleet-1 portus 5", "buy-fleet-supply", Args(("fleet_id", "north-fleet-1"), ("city_id", "portus"), ("tons", 5)));
        AssertLine("buy-fleet-supply north-fleet-1 fleet north-fleet-2 5", "buy-fleet-supply", Args(("fleet_id", "north-fleet-1"), ("provider_fleet_id", "north-fleet-2"), ("tons", 5)));
        AssertLine("buy-fleet-supply north-fleet-1 army north-army-1 5", "buy-fleet-supply", Args(("fleet_id", "north-fleet-1"), ("provider_army_id", "north-army-1"), ("tons", 5)));
        AssertLine("army-transfer north-army-1 north-army-2", "army-transfer", Args(("army_id", "north-army-1"), ("partner_army_id", "north-army-2")));
        AssertLine(
            "army-transfer north-army-1 north-army-2 units=0,1 supply=10 back-money=5 unit-steps=a0:b,a1:a",
            "army-transfer",
            Args(("army_id", "north-army-1"), ("partner_army_id", "north-army-2"), ("units", new JsonArray(0, 1)), ("supply", 10),
                ("back_money", 5), ("unit_steps", new JsonArray("a0:b", "a1:a"))));
        AssertLine(
            "split-army north-army-1 north-army-2 0,1 money=20",
            "split-army",
            Args(("army_id", "north-army-1"), ("new_army_id", "north-army-2"), ("unit_indexes", new JsonArray(0, 1)), ("money", 20)));
        AssertLine("split-fleet north-fleet-1 north-fleet-2 5 supply=10", "split-fleet", Args(("fleet_id", "north-fleet-1"), ("new_fleet_id", "north-fleet-2"), ("ships", 5), ("supply_tons", 10)));
        AssertLine("join-units north-army-1 0 1", "join-units", Args(("army_id", "north-army-1"), ("unit_indexes", new JsonArray(0, 1))));
        AssertLine("rename-unit north-army-1 0 Legio I", "rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", "Legio I")));
        AssertLine("transfer-money north-army-1 -50 via north-fleet-1", "transfer-money", Args(("unit_id", "north-army-1"), ("amount", -50), ("via_fleet_id", "north-fleet-1")));
        AssertLine("transfer-money north-army-1 100", "transfer-money", Args(("unit_id", "north-army-1"), ("amount", "100")));
        AssertLine("disembark-army north-army-1", "disembark-army", Args(("army_id", "north-army-1")));
        AssertLine("disembark-army north-army-1 4 3", "disembark-army", Args(("army_id", "north-army-1"), ("x", 4), ("y", 3)));
        AssertLine("order-city arx fortify 1", "order-city", Args(("city_id", "arx"), ("order_id", "fortify"), ("points", 1)));
        AssertLine("fleet-transfer north-fleet-1 north-fleet-2 1 1 0", "fleet-transfer", Args(("from_fleet_id", "north-fleet-1"), ("to_fleet_id", "north-fleet-2"), ("ships", 1), ("supply_tons", 1), ("money", 0)));
        AssertLine("end", "end", null);
        AssertLine("peace-no", "peace-no", null);
    }

    [Fact]
    public void Missing_mistyped_extra_and_out_of_range_arguments_are_refused()
    {
        Refused("move", Args(("army_id", "north-army-1"), ("x", 4)));
        Refused("move", Args(("army_id", "north-army-1"), ("x", "four"), ("y", 2)));
        Refused("move", Args(("army_id", "north-army-1"), ("x", 4.5), ("y", 2)));
        Refused("move", Args(("army_id", "north-army-1"), ("x", -1), ("y", 2)));
        Refused("move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 2_000_000)));
        Refused("move", Args(("army_id", 7), ("x", 4), ("y", 2)));
        Refused("move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 2), ("path", "C:\\tmp\\a.json")));
        Refused("move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 2), ("request_id", "r1")));
        Refused("move", Args(("army_id", "north-army-1"), ("x", new JsonArray(4)), ("y", 2)));
        Refused("set-tax", Args(("rate", true)));
        Refused("set-tax", null);
        Refused("end", Args(("x", 1)));
        Refused("rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", "Legio\tI")));
        Refused("rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", " Legio")));
        Refused("rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", "Légio")));
        Refused("rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", string.Empty)));
        Refused("rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", new string('a', 24))));
        Refused("rename-unit", Args(("army_id", "north-army-1"), ("unit_index", 0), ("name", "Legio  I")));
        Refused("disembark-army", Args(("army_id", "north-army-1"), ("x", 1)));
        Refused("buy", Args(("army_id", "north-army-1"), ("tons", 5)));
        Refused("buy-fleet-supply", Args(("fleet_id", "north-fleet-1"), ("tons", 5)));
        Refused("army-transfer", Args(("army_id", "north-army-1"), ("partner_army_id", "north-army-2"), ("unit_steps", new JsonArray("x0:b"))));
        Refused("army-transfer", Args(("army_id", "north-army-1"), ("partner_army_id", "north-army-2"), ("unit_steps", new JsonArray("a0:b\n"))));
        Refused("join-units", Args(("army_id", "north-army-1"), ("unit_indexes", new JsonArray(0))));
        Refused("join-units", Args(("army_id", "north-army-1"), ("unit_indexes", new JsonArray("a", "b"))));
    }

    [Fact]
    public void Every_order_command_of_the_engine_has_exactly_one_order_verb()
    {
        var kinds = typeof(ICommand).Assembly.GetTypes()
            .Where(type => !type.IsInterface && !type.IsAbstract && typeof(ICommand).IsAssignableFrom(type))
            .Select(CommandKindOfType)
            .Where(kind => !AiOnlyKinds.Contains(kind))
            .OrderBy(kind => kind, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(OrderGateway.VerbByKind.Keys.OrderBy(kind => kind, StringComparer.Ordinal), kinds);
        Assert.Equal(
            OrderGateway.VerbByKind.Values.Append("peace-no").Append("end").OrderBy(verb => verb, StringComparer.Ordinal),
            OrderGateway.Verbs);
        Assert.All(OrderGateway.Verbs, verb => Assert.True(OrderGateway.IsOrderVerb(verb)));
    }

    private static string CommandKindOfType(Type commandType)
    {
        var constructor = commandType.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var arguments = constructor.GetParameters().Select(PlaceholderFor).ToArray();
        return ((ICommand)constructor.Invoke(arguments)).Kind;
    }

    private static object? PlaceholderFor(ParameterInfo parameter)
    {
        var type = parameter.ParameterType;
        if (type == typeof(string))
        {
            return "placeholder";
        }

        if (type == typeof(int))
        {
            return 0;
        }

        if (type == typeof(int?))
        {
            return null;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueList<>))
        {
            return type.GetProperty("Empty", BindingFlags.Public | BindingFlags.Static)!.GetValue(null);
        }

        if (type.IsEnum)
        {
            return parameter.HasDefaultValue ? parameter.DefaultValue : Enum.GetValues(type).GetValue(0);
        }

        throw new NotSupportedException($"No placeholder for a parameter of type '{type}'.");
    }

    private static void AssertLine(string expected, string verb, JsonObject? arguments)
    {
        var refusal = OrderGateway.TryBuild(verb, arguments, out var line);

        Assert.Null(refusal);
        Assert.Equal(expected, line);
        Assert.DoesNotContain(line, character => character is '\n' or '\r' or '\t');
    }

    private static void Refused(string verb, JsonObject? arguments)
    {
        var refusal = OrderGateway.TryBuild(verb, arguments, out var line);

        Assert.Equal(OrderCodes.InvalidArguments, refusal?.Code);
        Assert.Equal(string.Empty, line);
    }
}
