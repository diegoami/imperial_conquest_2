using System.Text.Json.Nodes;

namespace IC2.Host.Orders;

public static class BattleGateway
{
    public static IReadOnlyCollection<string> Actions { get; } =
        new[] { "show", "place", "move", "attack", "shoot", "clear", "end", "general_on", "general_off", "surrender" };

    public static IReadOnlyDictionary<string, IReadOnlyList<OrderShape>> Shapes { get; } =
        new Dictionary<string, IReadOnlyList<OrderShape>>(StringComparer.Ordinal)
        {
            ["show"] = [],
            ["place"] = [Number("unit"), Number("x"), Number("y")],
            ["move"] = [Number("unit"), Number("x"), Number("y")],
            ["attack"] = [Number("unit"), Number("enemy")],
            ["shoot"] = [Number("unit"), Number("enemy")],
            ["clear"] = [Number("unit")],
            ["end"] = [],
            ["general_on"] = [],
            ["general_off"] = [],
            ["surrender"] = [],
        };

    public static OrderRefusal? TryBuild(string? action, JsonObject? arguments, out string line)
    {
        if (action is "undo" or "accept")
        {
            line = string.Empty;
            return new OrderRefusal(OrderCodes.VerbNotAllowed, $"'battle {action}' is never offered to a seat.");
        }

        if (action is null || !Shapes.TryGetValue(action, out var shapes))
        {
            line = string.Empty;
            return new OrderRefusal(OrderCodes.VerbNotAllowed, $"'{action}' is not a battle order.");
        }

        var parsed = new OrderArguments("battle " + action, arguments);
        line = action switch
        {
            "show" => "battle show",
            "place" or "move" => $"battle {action} {parsed.Number("unit")} {parsed.Number("x")} {parsed.Number("y")}",
            "attack" or "shoot" => $"battle {action} {parsed.Number("unit")} {parsed.Number("enemy")}",
            "clear" => $"battle clear {parsed.Number("unit")}",
            "general_on" => "battle general on",
            "general_off" => "battle general off",
            "surrender" => "battle surrender yes",
            _ => "battle end",
        };
        parsed.Finish();
        if (parsed.Error is { } error)
        {
            line = string.Empty;
            return new OrderRefusal(OrderCodes.InvalidArguments, error);
        }

        return null;
    }

    private static OrderShape Number(string name) => new(name, "number", true, 0, OrderArguments.Limit);
}
