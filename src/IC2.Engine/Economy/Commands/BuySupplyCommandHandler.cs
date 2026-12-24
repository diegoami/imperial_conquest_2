using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Naval;

namespace IC2.Engine.Economy.Commands;

/// <summary>
/// Wires <see cref="SupplyPurchase.BuyForArmy"/> behind the command seam —
/// <c>docs/task-catalogue.md</c> "T41 Thin CLI demo on the toy world", moved to the new API by "T38
/// Supply dialog follow-ups, treasury ↔ purse transfers, and automatic resupply" (issue #78). Every
/// rejection this handler adds is a command-layer concern (does the army/city exist, is it yours, is the
/// request even well-formed); the purchase rule itself — free at an owned city, <c>amount / 5</c> abroad,
/// clamped by stock/room/money rather than rejected for exceeding any of them — stays entirely inside
/// <see cref="SupplyPurchase"/>.
/// </summary>
/// <remarks>
/// T38 (#78, Done-when 1): <see cref="SupplyPurchase.BuyForArmy"/> no longer throws for a request that
/// exceeds the city's stock or the buyer's affordable room — it clamps <c>AdmittedTons</c> instead, so
/// this handler no longer needs the pre-check or the <c>catch</c> the old, throwing version required.
/// It still validates the city holds a resolvable owner nation, since <see cref="SupplyPurchase.BuyForArmy"/>
/// now takes that nation as a parameter (Done-when 5, the seller's credit).
/// <para>
/// Issue #147's folded direction (T46 Done-when 11) adds the fleet-provider branch: exactly one of
/// <see cref="BuySupplyCommand.CityId"/>/<see cref="BuySupplyCommand.ProviderFleetId"/> must be set, and
/// the fleet-provider path moves tons only — no talents change hands — matching
/// <see cref="BuySupplyCommand"/>'s own remarks on the payment leg's <c>[open]</c> tag. The buyer's room
/// uses <see cref="SupplyCapacity.ArmyDialogCapacityTons"/> (the dialog's <c>+1</c> bonus), the same cap
/// <see cref="SupplyPurchase.BuyForArmy"/> already uses for the city path — this is the same
/// <c>TUnitMap_SupplyArmy</c> → <c>TAFSupply</c> dialog either way, only the provider kind differs.
/// </para>
/// <para>
/// <strong>Rejection precedence is decided, not incidental (T50 Done-when 3, issue #165 item 2).</strong>
/// <c>command.Tons &lt;= 0</c> is checked before either provider is looked up, so
/// <c>BuySupplyCommand(nation, army, "no-such-city", 0)</c> returns <see cref="BuySupplyRejections.InvalidAmount"/>,
/// never <see cref="BuySupplyRejections.UnknownCity"/>. <c>[designed]</c>: no report covers rejection
/// precedence for this dialog at all, so this is a free choice, made and pinned here rather than left to
/// drift with the next unrelated change. The amount check stays hoisted above both provider branches
/// (T46's shape, kept) because it is the one well-formedness check every branch shares — checking it once,
/// before any state lookup, is simpler than duplicating <c>Tons &lt;= 0</c> inside
/// <see cref="HandleCityProvider"/> and <see cref="HandleFleetProvider"/> to reproduce the older
/// per-branch order, and a malformed request is rejected on its own shape before the handler spends a
/// lookup on it. Pinned by
/// <c>BuySupplyCommandHandlerTests.An_unknown_city_and_a_non_positive_amount_together_reject_as_invalid_amount</c>.
/// </para>
/// </remarks>
[CommandHandler]
public sealed class BuySupplyCommandHandler : ICommandHandler<BuySupplyCommand>
{
    /// <inheritdoc/>
    public CommandOutcome Handle(BuySupplyCommand command, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(context);

        var state = context.State;
        var army = state.ArmyById(command.ArmyId);
        if (army is null)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.UnknownArmy, $"'{command.ArmyId}' is not a known army.");
        }

        if (!string.Equals(army.Nation, command.IssuingNationId, StringComparison.Ordinal))
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.NotYourArmy,
                $"Army '{army.Id}' belongs to '{army.Nation}', not '{command.IssuingNationId}'.");
        }

        // A negative amount returns supply to an own provider (issue #2195); only zero is refused here, and a
        // foreign city refuses a negative one below.
        if (command.Tons == 0 || command.Tons == int.MinValue)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.InvalidAmount, "Must move a non-zero number of tons.");
        }

        var hasCityProvider = command.CityId is not null;
        var hasFleetProvider = command.ProviderFleetId is not null;
        var hasArmyProvider = command.ProviderArmyId is not null;
        if ((hasCityProvider ? 1 : 0) + (hasFleetProvider ? 1 : 0) + (hasArmyProvider ? 1 : 0) != 1)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.InvalidProvider,
                "Exactly one of a provider city, a provider fleet or a provider army must be named.");
        }

        return hasCityProvider ? HandleCityProvider(command, context, state, army)
            : hasFleetProvider ? HandleFleetProvider(command, context, state, army)
            : HandleArmyProvider(command, context, state, army);
    }

    private static CommandOutcome HandleCityProvider(BuySupplyCommand command, CommandContext context, GameState state, ArmyState army)
    {
        var city = state.CityById(command.CityId!);
        if (city is null)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.UnknownCity, $"'{command.CityId}' is not a known city.");
        }

        // T50 Done-when 5 (issue #167): TAFSupply_FindProviders offers "every city within one tile" --
        // this path never checked it, unlike HandleFleetProvider (below) and the fleet-buys-at-a-city
        // path (Naval.Commands.BuyFleetSupplyCommandHandler.HandleCityProvider), which both already do.
        var distance = LandingTile.ChebyshevDistance(new GridPoint(army.X, army.Y), new GridPoint(city.X, city.Y));
        if (distance > context.Ruleset.Economy.CommandAdjacencyRadiusTiles)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.CityNotWithinRange,
                $"City '{city.Id}' is not within one tile of army '{army.Id}'.");
        }

        // Review round 1, N7: the city itself is known -- its owner nation is the problem -- so this is
        // UnresolvableCityOwner, not UnknownCity. Defensive: unreachable while every city's Owner names a
        // real nation, which the loaded data always satisfies today.
        var sellingCityNation = state.NationById(city.Owner);
        if (sellingCityNation is null)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.UnresolvableCityOwner, $"City '{city.Id}''s owner '{city.Owner}' is not a known nation.");
        }

        // T50 Done-when 5 (issue #167): TAFSupply_FindProviders offers only a city "whose owner is not at
        // war with the buyer" -- this path never checked it either. Q9's free-vs-paid rule is untouched:
        // "abroad" still means a foreign city, never a distant one, so this gate sits beside that rule,
        // not inside it -- SupplyPurchase.BuyForArmy decides free-vs-paid exactly as it always has.
        var isOwnCity = string.Equals(city.Owner, army.Nation, StringComparison.Ordinal);
        if (!isOwnCity)
        {
            var warCode = context.Ruleset.Diplomacy.StateCodes.War;
            if (state.Relations.Get(army.Nation, city.Owner) == warCode)
            {
                return CommandOutcome.Reject(
                    BuySupplyRejections.CityOwnerAtWar,
                    $"City '{city.Id}''s owner '{city.Owner}' is at war with '{army.Nation}'.");
            }
        }

        if (command.Tons < 0)
        {
            if (!isOwnCity)
            {
                return CommandOutcome.Reject(
                    BuySupplyRejections.InvalidAmount, "Supplies can only be returned to a city of your own.");
            }

            var returned = SupplyReturn.Admit(-command.Tons, army.SupplyTons, int.MaxValue - city.SupplyTons);
            context.Events.Publish(new ArmySupplyPurchased(
                army.Id, army.Nation, city.Id, command.Tons, -returned, 0, true));
            return CommandOutcome.Accept(state with
            {
                Armies = ValueList.From(state.Armies.Select(a =>
                    string.Equals(a.Id, army.Id, StringComparison.Ordinal) ? army with { SupplyTons = army.SupplyTons - returned } : a)),
                Cities = ValueList.From(state.Cities.Select(c =>
                    string.Equals(c.Id, city.Id, StringComparison.Ordinal) ? city with { SupplyTons = city.SupplyTons + returned } : c)),
            });
        }

        var result = SupplyPurchase.BuyForArmy(army, city, context.IssuingNation, sellingCityNation, command.Tons, context.Ruleset);

        context.Events.Publish(new ArmySupplyPurchased(
            army.Id, army.Nation, city.Id, command.Tons, result.AdmittedTons, result.TalentsPaid, result.WasFreeOwnCity));

        var updatedArmies = state.Armies.Select(a =>
            string.Equals(a.Id, army.Id, StringComparison.Ordinal) ? result.Army : a);
        var updatedCities = state.Cities.Select(c =>
            string.Equals(c.Id, city.Id, StringComparison.Ordinal) ? result.City : c);
        var updatedNations = state.Nations.Select(n =>
            string.Equals(n.Id, result.BuyerNation.Id, StringComparison.Ordinal)
                ? result.BuyerNation
                : string.Equals(n.Id, result.SellingCityNation.Id, StringComparison.Ordinal)
                    ? result.SellingCityNation
                    : n);

        return CommandOutcome.Accept(state with
        {
            Armies = ValueList.From(updatedArmies),
            Cities = ValueList.From(updatedCities),
            Nations = ValueList.From(updatedNations),
        });
    }

    /// <summary>Issue #147's folded direction: the army buys supply from one of its own nation's fleets.</summary>
    private static CommandOutcome HandleFleetProvider(BuySupplyCommand command, CommandContext context, GameState state, ArmyState army)
    {
        var providerFleetId = command.ProviderFleetId!;
        var provider = state.FleetById(providerFleetId);
        if (provider is null)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.UnknownProviderFleet, $"'{providerFleetId}' is not a known fleet.");
        }

        // TAFSupply_FindProviders offers only the buyer's own nation's fleets -- a fleet provider is
        // never foreign, unlike a city provider.
        if (!string.Equals(provider.Nation, army.Nation, StringComparison.Ordinal))
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.ProviderFleetNotYours,
                $"Fleet '{provider.Id}' belongs to '{provider.Nation}', not '{army.Nation}'.");
        }

        if (provider.IsUnderConstruction)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.ProviderFleetUnderConstruction, $"Fleet '{provider.Id}' is still under construction.");
        }

        var distance = LandingTile.ChebyshevDistance(new GridPoint(army.X, army.Y), new GridPoint(provider.X, provider.Y));
        if (distance > context.Ruleset.Economy.CommandAdjacencyRadiusTiles)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.ProviderFleetNotWithinRange,
                $"Fleet '{provider.Id}' is not within one tile of army '{army.Id}'.");
        }

        // DoD 8/#147 [open]: no talents change hands here -- see BuySupplyCommand's remarks. Same dialog
        // capacity (with the +1 bonus) SupplyPurchase.BuyForArmy already uses for the city path.
        var capacity = SupplyCapacity.ArmyDialogCapacityTons(army.TotalTroops, context.Ruleset);
        var room = capacity - army.SupplyTons; // not floored at 0, matching SupplyPurchase's model.
        var admittedTons = command.Tons < 0
            ? -SupplyReturn.Admit(-command.Tons, army.SupplyTons,
                Math.Max(0, SupplyCapacity.FleetCapacityTons(provider.Ships, context.Ruleset) - provider.SupplyTons))
            : Math.Min(command.Tons, Math.Min(provider.SupplyTons, room));

        var updatedArmy = army with { SupplyTons = army.SupplyTons + admittedTons };
        var updatedProvider = provider with { SupplyTons = provider.SupplyTons - admittedTons };

        context.Events.Publish(new ArmySupplyPurchasedFromFleet(army.Id, army.Nation, provider.Id, command.Tons, admittedTons));

        var updatedArmies = state.Armies.Select(a =>
            string.Equals(a.Id, army.Id, StringComparison.Ordinal) ? updatedArmy : a);
        var updatedFleets = state.Fleets.Select(f =>
            string.Equals(f.Id, provider.Id, StringComparison.Ordinal) ? updatedProvider : f);

        return CommandOutcome.Accept(state with
        {
            Armies = ValueList.From(updatedArmies),
            Fleets = ValueList.From(updatedFleets),
        });
    }

    /// <summary>
    /// The owner's decision of 2026-10-22: an army takes supply from an adjacent own army, free, up to its
    /// dialog room and the provider's stock, under both rulesets. A recorded difference: the original's
    /// <c>TAFSupply_FindProviders</c> offers no army (<c>2026-10-09-supply-providers-and-transfer-clamps.md</c>).
    /// </summary>
    private static CommandOutcome HandleArmyProvider(BuySupplyCommand command, CommandContext context, GameState state, ArmyState army)
    {
        var providerArmyId = command.ProviderArmyId!;
        var provider = state.ArmyById(providerArmyId);
        if (provider is null)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.UnknownProviderArmy, $"'{providerArmyId}' is not a known army.");
        }

        if (!string.Equals(provider.Nation, army.Nation, StringComparison.Ordinal)
            || provider.IsEmbarked
            || string.Equals(provider.Id, army.Id, StringComparison.Ordinal))
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.ProviderArmyNotEligible,
                $"Army '{provider.Id}' cannot supply army '{army.Id}': it must be another of your armies, on land.");
        }

        var distance = LandingTile.ChebyshevDistance(new GridPoint(army.X, army.Y), new GridPoint(provider.X, provider.Y));
        if (distance > context.Ruleset.Economy.CommandAdjacencyRadiusTiles)
        {
            return CommandOutcome.Reject(
                BuySupplyRejections.ProviderArmyNotWithinRange,
                $"Army '{provider.Id}' is not within one tile of army '{army.Id}'.");
        }

        var capacity = SupplyCapacity.ArmyDialogCapacityTons(army.TotalTroops, context.Ruleset);
        var admittedTons = command.Tons < 0
            ? -SupplyReturn.Admit(-command.Tons, army.SupplyTons,
                Math.Max(0, SupplyCapacity.ArmyDialogCapacityTons(provider.TotalTroops, context.Ruleset) - provider.SupplyTons))
            : Math.Max(0, Math.Min(command.Tons, Math.Min(provider.SupplyTons, capacity - army.SupplyTons)));

        context.Events.Publish(new ArmySupplyTakenFromArmy(army.Id, army.Nation, provider.Id, command.Tons, admittedTons));

        var updatedArmies = state.Armies.Select(a =>
            string.Equals(a.Id, army.Id, StringComparison.Ordinal) ? army with { SupplyTons = army.SupplyTons + admittedTons }
            : string.Equals(a.Id, provider.Id, StringComparison.Ordinal) ? provider with { SupplyTons = provider.SupplyTons - admittedTons }
            : a);

        return CommandOutcome.Accept(state with { Armies = ValueList.From(updatedArmies) });
    }
}
