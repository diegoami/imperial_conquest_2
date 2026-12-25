using IC2.Engine.Battle.Commands;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy.Commands;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Movement.Commands;
using IC2.Engine.Presentation;
using IC2.Engine.Naval.Commands;
using IC2.Engine.Strength;
using IC2.Host.Campaigns;
using IC2.Host.Orders;
using IC2.Slice.UI;

namespace IC2.Host.Observation;

public static class PlanViews
{
    private static readonly SystemRegistry Registry = SystemRegistry.FromEngineAssembly();

    public static PlanResult<MovesView> Moves(CampaignSnapshot snapshot, string nationId, string unitId)
    {
        var state = snapshot.State;
        var world = snapshot.World;
        var dispatcher = Dispatcher(snapshot);

        if (state.ArmyById(unitId) is { } army)
        {
            if (army.Nation != nationId)
            {
                return Refuse<MovesView>(OrderCodes.NotYourUnit, $"'{unitId}' is not an army of '{nationId}'.");
            }

            // The order refuses water, and no army ever ends on a town, so those tiles are not tried.
            var cells = world.Terrain.View(world.Width, world.Height);
            var towns = state.Cities.Where(city => Math.Max(Math.Abs(city.X - army.X), Math.Abs(city.Y - army.Y)) <= army.Moves)
                .Select(city => (city.X, city.Y)).ToHashSet();
            return new PlanResult<MovesView>(
                new MovesView(
                    army.Id,
                    "army",
                    army.Moves,
                    Reach(
                        army.X, army.Y, army.Moves, world,
                        (x, y) => world.TileTypeByCode(cells[(y * world.Width) + x])?.PassableByArmies == true && !towns.Contains((x, y)),
                        (x, y) => dispatcher.Dispatch(state, new MoveArmyCommand(nationId, army.Id, x, y, MoveWalkPolicy.HumanSecondWalk)),
                        result => result.Events.OfType<ArmyMoved>().FirstOrDefault()?.MovesSpent,
                        result => result.State.ArmyById(army.Id) is { } moved ? (moved.X, moved.Y) : null)),
                null);
        }

        if (state.FleetById(unitId) is { } fleet)
        {
            if (fleet.Nation != nationId)
            {
                return Refuse<MovesView>(OrderCodes.NotYourUnit, $"'{unitId}' is not a fleet of '{nationId}'.");
            }

            return new PlanResult<MovesView>(
                new MovesView(
                    fleet.Id,
                    "fleet",
                    fleet.Moves,
                    Reach(
                        fleet.X, fleet.Y, fleet.Moves, world,
                        (_, _) => true,
                        (x, y) => dispatcher.Dispatch(state, new MoveFleetCommand(nationId, fleet.Id, x, y, MoveWalkPolicy.HumanSecondWalk)),
                        result => result.State.FleetById(fleet.Id) is { } moved ? fleet.Moves - moved.Moves : null,
                        result => result.State.FleetById(fleet.Id) is { } moved ? (moved.X, moved.Y) : null)),
                null);
        }

        return Refuse<MovesView>(OrderCodes.InvalidArguments, $"'{unitId}' is not an army or a fleet.");
    }

    /// <summary>The same tiles as one row of text per map row: <c>y: x/cost x/cost</c>.</summary>
    public static MovesView Compact(MovesView moves) => moves with
    {
        Tiles = [],
        Rows = moves.Tiles
            .GroupBy(tile => tile.Y)
            .OrderBy(row => row.Key)
            .Select(row => $"{row.Key}: {string.Join(' ', row.OrderBy(tile => tile.X).Select(tile => $"{tile.X}/{tile.Cost}"))}")
            .ToArray(),
    };

    public static PlanResult<AttackOptionsView> CheckAttack(CampaignSnapshot snapshot, string nationId, string attackerId)
    {
        var state = snapshot.State;
        var ruleset = snapshot.Ruleset;
        var dispatcher = Dispatcher(snapshot);
        var options = new List<AttackOption>();
        if (state.ArmyById(attackerId) is { } army)
        {
            if (army.Nation != nationId)
            {
                return Refuse<AttackOptionsView>(OrderCodes.NotYourUnit, $"'{attackerId}' is not an army of '{nationId}'.");
            }

            var strength = ArmyPower.Compute(army.Units, army.Morale, ruleset);
            foreach (var target in state.Armies.Where(target => target.Nation != nationId
                && AttackLegality.AreAdjacent(army.X, army.Y, target.X, target.Y)))
            {
                options.Add(Option(
                    target.Id, "army", target.Nation, state, ruleset, dispatcher, nationId,
                    strength, ArmyPower.Compute(target.Units, target.Morale, ruleset), snapshot.TacticalBattles, army.Id,
                    candidate => AttackLegality.Check(candidate, ruleset, new AttackArmyCommand(nationId, army.Id, target.Id))));
            }

            var siegeStrength = SiegeStrength.Attacker(army.Units, army.Morale, ruleset, ruleset.ArcherUnitTypeId);
            foreach (var city in state.Cities.Where(city => city.Owner != nationId
                && AttackLegality.AreAdjacent(army.X, army.Y, city.X, city.Y)))
            {
                options.Add(Option(
                    city.Id, "city", city.Owner, state, ruleset, dispatcher, nationId,
                    siegeStrength, SiegeDefence.Of(state, ruleset, city, nationId), false, army.Id,
                    candidate => AttackLegality.Check(candidate, ruleset, new BesiegeCityCommand(nationId, army.Id, city.Id))));
            }

            return new PlanResult<AttackOptionsView>(new AttackOptionsView(army.Id, "army", options), null);
        }

        if (state.FleetById(attackerId) is { } fleet)
        {
            if (fleet.Nation != nationId)
            {
                return Refuse<AttackOptionsView>(OrderCodes.NotYourUnit, $"'{attackerId}' is not a fleet of '{nationId}'.");
            }

            foreach (var target in state.Fleets.Where(target => target.Nation != nationId
                && !target.IsUnderConstruction
                && AttackLegality.AreAdjacent(fleet.X, fleet.Y, target.X, target.Y)))
            {
                options.Add(Option(
                    target.Id, "fleet", target.Nation, state, ruleset, dispatcher, nationId,
                    null, null, false, fleet.Id,
                    candidate => AttackLegality.Check(candidate, ruleset, new AttackFleetCommand(nationId, fleet.Id, target.Id))));
            }

            return new PlanResult<AttackOptionsView>(new AttackOptionsView(fleet.Id, "fleet", options), null);
        }

        return Refuse<AttackOptionsView>(OrderCodes.InvalidArguments, $"'{attackerId}' is not an army or a fleet.");
    }

    public static PlanResult<CityOrdersView> CityOrders(CampaignSnapshot snapshot, string nationId, string cityId)
    {
        var state = snapshot.State;
        if (state.CityById(cityId) is not { } city)
        {
            return Refuse<CityOrdersView>(OrderCodes.InvalidArguments, $"'{cityId}' is not a city.");
        }

        if (city.Owner != nationId)
        {
            return Refuse<CityOrdersView>(OrderCodes.NotYourCity, $"'{cityId}' belongs to '{city.Owner}', not '{nationId}'.");
        }

        var ruleset = snapshot.Ruleset;
        var fortify = FortifyCityModel.ForCity(state, city, ruleset);
        var recruit = RecruitUnitDialogModel.ForActiveNation(state, ruleset, snapshot.World);
        var fleet = BuildFleetDialogModel.ForActiveNation(state, ruleset, snapshot.World);
        return new PlanResult<CityOrdersView>(
            new CityOrdersView(
                city.Id,
                new FortifyQuote(
                    fortify.CurrentPercent,
                    fortify.MaxPercent,
                    fortify.MaxPoints,
                    fortify.MaxPoints > 0 ? fortify.CostFor(1) : 0,
                    fortify.RefusalMessage),
                recruit.UnitTypes.Select(type =>
                {
                    var bounds = recruit.TroopBoundsFor(type.Id);
                    return new RecruitQuote(
                        type.Id,
                        bounds.Minimum,
                        bounds.Maximum,
                        recruit.InitialCostFor(bounds.Maximum, type.Id),
                        recruit.QuarterlyCostFor(bounds.Maximum, type.Id),
                        recruit.RecruitRefusalReasonAt(city.Id));
                }).ToArray(),
                new FleetQuote(
                    fleet.MinShips, fleet.MaxShips, ruleset.Naval.BuildCostPerShip, fleet.BuildCity?.Id, fleet.PreOpenRefusalMessage)),
            null);
    }

    public static PlanResult<TaxPreviewView> TaxPreview(CampaignSnapshot snapshot, string nationId, int rate)
    {
        if (snapshot.State.NationById(nationId) is not { } nation)
        {
            return Refuse<TaxPreviewView>(OrderCodes.UnknownSeat, $"'{nationId}' holds no seat in this campaign.");
        }

        var taxation = TaxationDialogModel.ForActiveNation(snapshot.State, snapshot.Ruleset);
        if (rate < taxation.MinimumRate || rate > taxation.MaximumRate)
        {
            return Refuse<TaxPreviewView>(
                OrderCodes.InvalidArguments, $"'rate' must be between {taxation.MinimumRate} and {taxation.MaximumRate}.");
        }

        return new PlanResult<TaxPreviewView>(
            new TaxPreviewView(rate, taxation.IncomeFor(rate), nation.Treasury, nation.TaxBase),
            null);
    }

    private static CommandDispatcher Dispatcher(CampaignSnapshot snapshot) =>
        new(Registry, snapshot.Ruleset, snapshot.World, NullEventSink.Instance);

private static IReadOnlyList<MoveOption> Reach(
        int originX, int originY, int moves, World world,
        Func<int, int, bool> possible,
        Func<int, int, CommandResult> dispatch,
        Func<CommandResult, int?> cost,
        Func<CommandResult, (int X, int Y)?> arrived)
    {
        var tiles = new List<MoveOption>();
        for (var dx = -moves; dx <= moves; dx++)
        {
            for (var dy = -moves; dy <= moves; dy++)
            {
                var x = originX + dx;
                var y = originY + dy;
                if ((dx == 0 && dy == 0) || x < 0 || y < 0 || x >= world.Width || y >= world.Height || !possible(x, y))
                {
                    continue;
                }

                var result = dispatch(x, y);
                var position = result.IsAccepted ? arrived(result) : null;
                var spent = result.IsAccepted ? cost(result) : null;
                if (position is not { } at || at.X != x || at.Y != y || spent is not { } spentMoves || spentMoves <= 0)
                {
                    continue;
                }

                tiles.Add(new MoveOption(x, y, spentMoves));
            }
        }

        return tiles.OrderBy(tile => tile.Cost).ThenBy(tile => tile.Y).ThenBy(tile => tile.X).ToArray();
    }

    private static AttackOption Option(
        string targetId, string kind, string targetNationId,
        GameState state, Ruleset ruleset, CommandDispatcher dispatcher, string nationId,
        int? attackerStrength, int? defenderStrength, bool tactical, string attackerId,
        Func<GameState, CommandRejection?> check)
    {

        var codes = ruleset.Diplomacy.StateCodes;
        var declaresWar = !IsAtWar(state, codes, nationId, targetNationId);
        var begins = new List<string>();
        var ends = new List<string>();
        var candidate = state;
        if (declaresWar)
        {
            var declared = dispatcher.Dispatch(state, new DeclareWarCommand(nationId, targetNationId));
            candidate = declared.IsAccepted ? declared.State : state;
            var nations = state.Relations.NationIds;
            foreach (var a in nations)
            {
                foreach (var b in nations.Where(b => string.CompareOrdinal(a, b) < 0))
                {
                    var before = state.Relations.Get(a, b);
                    var now = candidate.Relations.Get(a, b);
                    if (before == now)
                    {
                        continue;
                    }

                    var pair = $"{a}:{b}";
                    if (now == codes.War)
                    {
                        begins.Add(pair);
                    }

                    if (before == codes.Trade || before == codes.Alliance)
                    {
                        ends.Add(pair);
                    }
                }
            }
        }

        var rejection = check(candidate);
        return new AttackOption(
            targetId, kind, targetNationId, rejection is null, rejection?.Code.Value, rejection?.Message,
            attackerStrength, defenderStrength, rejection is null && declaresWar,
            rejection is null ? begins : Array.Empty<string>(),
            rejection is null ? ends : Array.Empty<string>(),
            OpensBattle: tactical && kind == "army" && TacticalBattleSession.CanBeFought(state, attackerId, targetId, ruleset));
    }

    private static bool IsAtWar(GameState state, RelationStateCodes codes, string a, string b)
    {
        var relations = state.Relations;
        return relations.IndexOf(a) >= 0 && relations.IndexOf(b) >= 0 && relations.Get(a, b) == codes.War;
    }

    private static PlanResult<T> Refuse<T>(string code, string message) where T : class =>
        new(null, new PlanRefusal(code, message));
}
