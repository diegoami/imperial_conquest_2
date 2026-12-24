using IC2.Engine.Battle.Commands;
using IC2.Engine.Cities.Capture;
using IC2.Engine.Model;
using IC2.Engine.Strength;

namespace IC2.Host.Observation;

/// <summary>
/// The strength a city defends with if a nation besieges it now. It puts the engine's public parts together in the order of
/// <c>InstantBattleResolver.ResolveSiege</c>, which draws from the random stream and so cannot be asked (#2100).
/// SiegeDefenceTests compares it with the strength real sieges report.
/// </summary>
public static class SiegeDefence
{
    public static int? Of(GameState state, Ruleset ruleset, CityState city, string besiegerNationId)
    {
        var orderId = BattleCommandRuleset.FortificationOrderIdIn(ruleset);
        if (ruleset.CityOrders.Orders.FirstOrDefault(order => order.Id == orderId) is not { } fortify)
        {
            return null;
        }

        var strength = SiegeStrength.Defender(
            FortificationCode.AfterSiegeAttempt(city.FortificationCode, fortify),
            fortify,
            city.Loyalty,
            city.PopulationThousands,
            CapitalOwnership.IsAnyNationsCapital(state, city.Id),
            city.Owner != city.Allegiance,
            ruleset);
        if (state.NationById(city.Owner) is { } owner)
        {
            strength += CompleteDefenderStrength.GarrisonTerm(city.Id, owner, ruleset);
        }

        return besiegerNationId == city.Allegiance && besiegerNationId != city.Owner
            ? strength * (100 - ruleset.Siege.AttackerIsAllegianceDefenderReductionPercent) / 100
            : strength;
    }
}
