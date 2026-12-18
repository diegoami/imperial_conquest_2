using System.Globalization;
using System.Text.Json.Nodes;

namespace IC2.Host.Orders;

public sealed record OrderRefusal(string Code, string Message);

public static class OrderGateway
{
    public const int MaximumNameLength = 64;

    public static IReadOnlyDictionary<string, string> VerbByKind { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["armies.army-transfer"] = "army-transfer",
            ["armies.disband-army"] = "disband-army",
            ["armies.disband-unit"] = "disband-unit",
            ["armies.join-armies"] = "join-armies",
            ["armies.join-units"] = "join-units",
            ["armies.rename-unit"] = "rename-unit",
            ["armies.split-army"] = "split-army",
            ["armies.split-unit"] = "split-unit",
            ["battle.attack-army"] = "attack-army",
            ["battle.attack-fleet"] = "attack-fleet",
            ["battle.besiege-city"] = "besiege-city",
            ["city.order"] = "order-city",
            ["diplomacy.accept-peace-treaty"] = "peace-yes",
            ["diplomacy.accept-pending-offer"] = "accept-offer",
            ["diplomacy.decline-pending-offer"] = "decline-offer",
            ["diplomacy.declare-war"] = "declare-war",
            ["diplomacy.make-peace"] = "make-peace",
            ["diplomacy.propose-alliance"] = "propose-alliance",
            ["diplomacy.propose-trade"] = "propose-trade",
            ["economy.buy-supply"] = "buy",
            ["economy.set-tax"] = "set-tax",
            ["economy.transfer-money"] = "transfer-money",
            ["movement.move-army"] = "move",
            ["naval.buy-fleet-supply"] = "buy-fleet-supply",
            ["naval.disembark-army"] = "disembark-army",
            ["naval.embark-army"] = "embark-army",
            ["naval.fleet-to-fleet-transfer"] = "fleet-transfer",
            ["naval.join-fleets"] = "join-fleets",
            ["naval.move-fleet"] = "move-fleet",
            ["naval.order-fleet"] = "order-fleet",
            ["naval.repair-fleet"] = "repair-fleet",
            ["naval.scuttle-fleet"] = "scuttle-fleet",
            ["naval.split-fleet"] = "split-fleet",
            ["recruitment.hire-mercenary"] = "hire-mercenary",
            ["recruitment.mobilize-recruit-slot"] = "mobilize",
            ["recruitment.recruit-standing-unit"] = "recruit-standing",
            ["recruitment.disband-recruitment-slot"] = "disband-slot",
        };

    public static IReadOnlyCollection<string> Verbs { get; } =
        new[] { "peace-no", "end" }.Concat(VerbByKind.Values).OrderBy(verb => verb, StringComparer.Ordinal).ToArray();

    private static readonly Dictionary<string, Func<OrderArguments, string>> Lines =
        new(StringComparer.Ordinal)
        {
            ["move"] = a => J("move", a.Id("army_id"), a.Number("x"), a.Number("y")),
            ["move-fleet"] = a => J("move-fleet", a.Id("fleet_id"), a.Number("x"), a.Number("y")),
            ["attack-army"] = a => J("attack-army", a.Id("army_id"), a.Id("target_army_id")),
            ["attack-fleet"] = a => J("attack-fleet", a.Id("fleet_id"), a.Id("target_fleet_id")),
            ["besiege-city"] = a => J("besiege-city", a.Id("army_id"), a.Id("city_id")),
            ["disband-army"] = a => J("disband-army", a.Id("army_id")),
            ["join-armies"] = a => J("join-armies", a.Id("army_id"), a.Id("absorbed_army_id")),
            ["join-units"] = a => J("join-units", a.Id("army_id"), a.Indexes("unit_indexes", 2, spaced: true)),
            ["split-army"] = a => J(
                "split-army",
                a.Id("army_id"),
                a.Id("new_army_id"),
                a.Indexes("unit_indexes", 1),
                O("supply", a.OptionalNumber("supply_tons")),
                O("money", a.OptionalNumber("money"))),
            ["army-transfer"] = a => J(
                "army-transfer",
                a.Id("army_id"),
                a.Id("partner_army_id"),
                O("units", a.OptionalIndexes("units")),
                O("supply", a.OptionalNumber("supply")),
                O("money", a.OptionalNumber("money")),
                O("back-units", a.OptionalIndexes("back_units")),
                O("back-supply", a.OptionalNumber("back_supply")),
                O("back-money", a.OptionalNumber("back_money")),
                O("unit-steps", a.UnitSteps("unit_steps"))),
            ["split-unit"] = a => J("split-unit", a.Id("army_id"), a.Number("unit_index"), a.Number("troops")),
            ["rename-unit"] = a => J("rename-unit", a.Id("army_id"), a.Number("unit_index"), a.FreeText("name", MaximumNameLength)),
            ["disband-unit"] = a => J("disband-unit", a.Id("army_id"), a.Number("unit_index")),
            ["order-city"] = a => J("order-city", a.Id("city_id"), a.Id("order_id"), a.Number("points")),
            ["declare-war"] = a => J("declare-war", a.Id("nation_id")),
            ["make-peace"] = a => J("make-peace", a.Id("nation_id")),
            ["propose-alliance"] = a => J("propose-alliance", a.Id("nation_id")),
            ["propose-trade"] = a => J("propose-trade", a.Id("nation_id")),
            ["accept-offer"] = a => "accept-offer",
            ["decline-offer"] = a => "decline-offer",
            ["peace-yes"] = a => "peace-yes",
            ["peace-no"] = a => "peace-no",
            ["buy"] = Buy,
            ["buy-fleet-supply"] = BuyFleetSupply,
            ["transfer-money"] = a => J(
                "transfer-money",
                a.Id("unit_id"),
                a.Number("amount", nonNegative: false),
                a.Has("via_fleet_id") ? "via" : null,
                a.OptionalId("via_fleet_id")),
            ["set-tax"] = a => J("set-tax", a.Number("rate")),
            ["mobilize"] = a => J("mobilize", a.Number("slot"), a.Id("new_army_id")),
            ["hire-mercenary"] = a => J("hire-mercenary", a.Id("army_id"), a.Number("pool_slot")),
            ["recruit-standing"] = a => J("recruit-standing", a.Id("city_id"), a.Id("unit_type_id"), a.Number("troops")),
            ["disband-slot"] = a => J("disband-slot", a.Number("slot")),
            ["order-fleet"] = a => J("order-fleet", a.Id("city_id"), a.Number("ships"), a.Id("new_fleet_id")),
            ["repair-fleet"] = a => J("repair-fleet", a.Id("fleet_id"), a.Number("points")),
            ["scuttle-fleet"] = a => J("scuttle-fleet", a.Id("fleet_id")),
            ["split-fleet"] = a => J(
                "split-fleet",
                a.Id("fleet_id"),
                a.Id("new_fleet_id"),
                a.Number("ships"),
                O("supply", a.OptionalNumber("supply_tons")),
                O("money", a.OptionalNumber("money"))),
            ["join-fleets"] = a => J("join-fleets", a.Id("fleet_id"), a.Id("absorbed_fleet_id")),
            ["embark-army"] = a => J("embark-army", a.Id("army_id"), a.Id("fleet_id")),
            ["disembark-army"] = Disembark,
            ["fleet-transfer"] = a => J(
                "fleet-transfer",
                a.Id("from_fleet_id"),
                a.Id("to_fleet_id"),
                a.Number("ships"),
                a.Number("supply_tons"),
                a.Number("money")),
            ["end"] = a => "end",
        };

    public static OrderRefusal? TryBuild(string? verb, JsonObject? arguments, out string line)
    {
        if (verb is null || !Lines.TryGetValue(verb, out var build))
        {
            line = string.Empty;
            return new OrderRefusal(OrderCodes.VerbNotAllowed, $"'{verb}' is not an order a seat can give.");
        }

        var parsed = new OrderArguments(verb, arguments);
        line = build(parsed);
        parsed.Finish();
        if (parsed.Error is { } error)
        {
            line = string.Empty;
            return new OrderRefusal(OrderCodes.InvalidArguments, error);
        }

        return null;
    }

    public static bool IsOrderVerb(string verb) => Lines.ContainsKey(verb);

    private static string Buy(OrderArguments a)
    {
        if (a.Has("city_id"))
        {
            return J("buy", a.Id("army_id"), a.Id("city_id"), a.Number("tons"));
        }

        if (a.Has("fleet_id"))
        {
            return J("buy", a.Id("army_id"), "fleet", a.Id("fleet_id"), a.Number("tons"));
        }

        return J("buy", a.Id("army_id"), "army", a.Id("provider_army_id"), a.Number("tons"));
    }

    private static string BuyFleetSupply(OrderArguments a) =>
        a.Has("city_id")
            ? J("buy-fleet-supply", a.Id("fleet_id"), a.Id("city_id"), a.Number("tons"))
            : a.Has("provider_fleet_id")
                ? J("buy-fleet-supply", a.Id("fleet_id"), "fleet", a.Id("provider_fleet_id"), a.Number("tons"))
                : J("buy-fleet-supply", a.Id("fleet_id"), "army", a.Id("provider_army_id"), a.Number("tons"));

    private static string Disembark(OrderArguments a)
    {
        if (!a.Has("x") && !a.Has("y"))
        {
            return J("disembark-army", a.Id("army_id"));
        }

        return J("disembark-army", a.Id("army_id"), a.Number("x"), a.Number("y"));
    }

    private static string? O(string key, object? value) => value is null ? null : key + "=" + (value is int number ? number.ToString(CultureInfo.InvariantCulture) : value);

    private static string J(params object?[] parts) =>
        string.Join(
            ' ',
            parts.Where(part => part is not null)
                .Select(part => part is int number ? number.ToString(CultureInfo.InvariantCulture) : part!.ToString()));
}
