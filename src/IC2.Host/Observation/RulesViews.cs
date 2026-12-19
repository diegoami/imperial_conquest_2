using System.Text.Json.Nodes;
using IC2.Engine.Model;
using IC2.Host.Campaigns;
using IC2.Host.Orders;
using IC2.Slice.UI;

namespace IC2.Host.Observation;

public static class RulesViews
{
    public static RulesView Rules(CampaignSnapshot snapshot, Scenario? scenario, string? topic)
    {
        var asked = string.IsNullOrWhiteSpace(topic) ? "all" : topic.Trim();
        var everything = string.Equals(asked, "all", StringComparison.OrdinalIgnoreCase);
        var sections = HowToPlay.Sections(snapshot.Ruleset);
        var help = everything || string.Equals(asked, "how-to-play", StringComparison.OrdinalIgnoreCase)
            ? sections
            : sections.Where(section => string.Equals(section.Title, asked, StringComparison.OrdinalIgnoreCase)).ToArray();
        var orders = everything || string.Equals(asked, "orders", StringComparison.OrdinalIgnoreCase) ? Orders() : null;
        var facts = everything || string.Equals(asked, "facts", StringComparison.OrdinalIgnoreCase) ? Facts(snapshot.Ruleset, scenario) : null;

        if (help.Count == 0 && orders is null && facts is null)
        {
            throw new ArgumentException(
                $"'{topic}' is not a rules topic. Ask for all, how-to-play, orders, facts, or a section title: {string.Join("; ", sections.Select(section => section.Title))}.");
        }

        return new RulesView(everything ? "all" : asked, help.Count == 0 ? null : help, orders, facts);
    }

    public static IReadOnlyList<OrderReferenceView> Orders() =>
        OrderGateway.Verbs.Select(verb => new OrderReferenceView(verb, OrderGateway.Shapes[verb])).ToArray();

    public static JsonObject Facts(Ruleset ruleset, Scenario? scenario)
    {
        var condition = scenario?.Victory ?? new VictoryCondition(ruleset.Victory.DefaultCondition);
        var supply = ruleset.Economy.SupplyConsumption;
        var morale = ruleset.Economy.SupplyMorale;
        return new JsonObject
        {
            ["campaign"] = new JsonObject
            {
                ["condition"] = Name(condition.Type),
                ["goal"] = condition.Goal,
                ["turnLimit"] = scenario?.TurnLimit ?? ruleset.Victory.DefaultTurnLimit,
            },
            ["victory"] = new JsonObject
            {
                ["defaultCondition"] = Name(ruleset.Victory.DefaultCondition),
                ["totalConquestRequiresEveryCity"] = ruleset.Victory.TotalConquestRequiresEveryCity,
                ["hardEndYearBc"] = ruleset.Victory.HardEndYearBc,
                ["defaultTurnLimit"] = ruleset.Victory.DefaultTurnLimit,
            },
            ["calendar"] = new JsonObject
            {
                ["weekStep"] = ruleset.Calendar.WeekStep,
                ["seasonsPerYear"] = ruleset.Calendar.SeasonsPerYear,
                ["startYearBc"] = ruleset.Calendar.StartYearBc,
            },
            ["economy"] = new JsonObject
            {
                ["taxRateMinPercent"] = ruleset.Economy.TaxRateMinPercent,
                ["taxRateMaxPercent"] = ruleset.Economy.TaxRateMaxPercent,
                ["shipUpkeepPerQuarter"] = ruleset.Economy.ShipUpkeepPerQuarter,
                ["unityCap"] = ruleset.Economy.UnityCap,
                ["unityFloor"] = ruleset.Economy.UnityFloor,
                ["supplyTonsPerTalent"] = ruleset.Economy.SupplyTonsPerTalent,
                ["armySupplyTonsPerTroops"] = ruleset.Economy.ArmySupplyTonsPerTroops,
                ["fleetSupplyTonsPerShip"] = ruleset.Economy.FleetSupplyTonsPerShip,
                ["purseCapPerUnit"] = ruleset.Economy.PurseCapPerUnit,
                ["debtTreasuryFloor"] = ruleset.Economy.DebtTreasuryFloor,
                ["debtUnityThreshold"] = ruleset.Economy.DebtUnityThreshold,
                ["supplyConsumption"] = new JsonObject
                {
                    ["consumptionBaseValue"] = supply.ConsumptionBaseValue,
                    ["consumptionDivisor"] = supply.ConsumptionDivisor,
                    ["fleetEmbarkedDivisor"] = supply.FleetEmbarkedDivisor,
                    ["seasonValues"] = new JsonArray(supply.SeasonValues.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray()),
                },
                ["supplyMorale"] = new JsonObject
                {
                    ["decayThresholdPercent"] = morale.DecayThresholdPercent,
                    ["deadBandUpperPercent"] = morale.DeadBandUpperPercent,
                    ["decayAmount"] = morale.DecayAmount,
                    ["regenAmount"] = morale.RegenAmount,
                    ["moraleFloor"] = morale.MoraleFloor,
                    ["moraleCeiling"] = morale.MoraleCeiling,
                    ["movesPenaltyOnDecay"] = morale.MovesPenaltyOnDecay,
                    ["baseMovesMax"] = morale.BaseMovesMax,
                    ["movesReductionCap"] = morale.MovesReductionCap,
                },
            },
            ["recruitment"] = new JsonObject
            {
                ["troopsPerCostUnit"] = ruleset.Recruitment.TroopsPerCostUnit,
                ["maxSlots"] = ruleset.Recruitment.MaxSlots,
                ["mercenaryPoolSlots"] = ruleset.Recruitment.MercenaryPoolSlots,
                ["mobilizationCapPercent"] = ruleset.Recruitment.MobilizationCapPercent,
                ["recruitTownMinFortificationPercent"] = ruleset.Recruitment.RecruitTownMinFortificationPercent,
            },
            ["armyManagement"] = new JsonObject
            {
                ["maxUnitsPerArmy"] = ruleset.ArmyManagement.MaxUnitsPerArmy,
                ["maxTroopsPerArmy"] = ruleset.ArmyManagement.MaxTroopsPerArmy,
                ["maxArmies"] = ruleset.ArmyManagement.MaxArmies,
                ["splitMinUnits"] = ruleset.ArmyManagement.SplitMinUnits,
            },
            ["naval"] = new JsonObject
            {
                ["buildCostPerShip"] = ruleset.Naval.BuildCostPerShip,
                ["orderMinShips"] = ruleset.Naval.OrderMinShips,
                ["orderMaxShips"] = ruleset.Naval.OrderMaxShips,
                ["transportTroopsPerShip"] = ruleset.Naval.TransportTroopsPerShip,
                ["joinMaxShips"] = ruleset.Naval.JoinMaxShips,
                ["splitMinShips"] = ruleset.Naval.SplitMinShips,
                ["maxConditionPercent"] = ruleset.Naval.MaxConditionPercent,
            },
            ["terrain"] = new JsonObject
            {
                ["defaultMoveCost"] = ruleset.Terrain.DefaultMoveCost,
                ["moveCosts"] = new JsonArray(ruleset.Terrain.MoveCosts.Select(cost => (JsonNode?)new JsonObject
                {
                    ["tileTypeId"] = cost.TileTypeId,
                    ["moveCost"] = cost.MoveCost,
                }).ToArray()),
            },
            ["cityOrders"] = new JsonObject
            {
                ["fortifyWeeklyPointCap"] = ruleset.CityOrders.FortifyWeeklyPointCap,
                ["orders"] = new JsonArray(ruleset.CityOrders.Orders.Select(order => (JsonNode?)new JsonObject
                {
                    ["id"] = order.Id,
                    ["maxPercent"] = order.MaxPercent,
                    ["costPerPointPerPopulationThousand"] = order.CostPerPointPerPopulationThousand,
                    ["refusedWhileUnderSiege"] = order.RefusedWhileUnderSiege,
                }).ToArray()),
            },
            ["unitTypes"] = new JsonArray(ruleset.UnitTypes.Select(unit => (JsonNode?)new JsonObject
            {
                ["id"] = unit.Id,
                ["name"] = unit.Name,
                ["moves"] = unit.Moves,
                ["standardBattalionSize"] = unit.StandardBattalionSize,
                ["recruitCost"] = unit.RecruitCost,
                ["quarterlyPrice"] = unit.QuarterlyPrice,
                ["shots"] = unit.Shots,
                ["range"] = unit.Range,
            }).ToArray()),
        };
    }

    private static string Name<V>(V value) where V : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
