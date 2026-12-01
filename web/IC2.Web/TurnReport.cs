using System.Reflection;
using System.Text.RegularExpressions;
using IC2.Engine.Ai;
using IC2.Engine.Battle;
using IC2.Engine.Calendar;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Movement.Commands;
using IC2.Engine.Naval;
using IC2.Engine.News;
using IC2.Engine.Presentation;

namespace IC2.Web;

internal sealed record ReportEntry(int Number, string Text, GridPoint? Place, int Rank, BattleResult? Battle, string? Decision);
internal sealed record CampaignReport(int Turn, string Action, ReportEntry[] Entries);

internal static class TurnReport
{
    private static readonly Regex Placeholder = new(@"\{(?<name>[A-Za-z][A-Za-z0-9]*)\}|<(?<name>[A-Za-z][A-Za-z0-9]*)(?:\[[^<>]*\])?>");
    private static readonly Regex Words = new("(?<=[a-z0-9])(?=[A-Z])");

    public static CampaignReport Build(GameSession session, string human, IReadOnlyList<DomainEvent> events,
        StrategicTravelBatch timeline, GameState before, string action = "End turn")
    {
        var entries = events.Select(item =>
        {
            var context = timeline.Steps.FirstOrDefault(step => step.Events.Any(candidate => ReferenceEquals(candidate, item)))?.Before ?? before;
            var properties = item.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .ToDictionary(property => property.Name, property => property.GetValue(item), StringComparer.OrdinalIgnoreCase);
            if (item is AiTurnDecided or SeatHandoffRequested or FleetLaunched)
                return new ReportEntry(0, Describe(context, item, properties, null), null, 2, null, null);
            var battle = (item as BattleResolved)?.Result;
            var candidates = properties.Values.OfType<string>().ToArray();
            var place = Location(context, item, battle, candidates);
            var humanNation = context.NationById(human)?.Name;
            var involvesHuman = candidates.Contains(human) || (humanNation is not null && candidates.Contains(humanNation)) ||
                candidates.Any(id => context.ArmyById(id)?.Nation == human || context.FleetById(id)?.Nation == human ||
                    context.CityById(id)?.Owner == human) ||
                battle?.AttackerNationId == human || battle?.DefenderNationId == human;
            var nearHome = place is { } point && context.Cities.Any(city => city.Owner == human &&
                Math.Max(Math.Abs(city.X - point.X), Math.Abs(city.Y - point.Y)) <= 8);
            var decision = item is PendingDiplomaticOfferAnnounced offer && offer.TargetNationId == human
                ? "offer" : battle is { Kind: BattleKind.Siege } && battle.DefenderNationId == human ? "siege" : null;
            return new ReportEntry(0, Describe(context, item, properties, battle), place,
                involvesHuman ? 0 : nearHome ? 1 : 2, battle, decision);
        }).OrderBy(entry => entry.Rank).Select((entry, index) => entry with { Number = index + 1 }).ToArray();
        return new(session.State.Calendar.TurnIndex, action, entries);
    }

    private static GridPoint? Location(GameState state, DomainEvent item, BattleResult? battle, string[] values)
    {
        if (item is ArmyMoved moved)
            return new(moved.ToX, moved.ToY);
        if (item is FleetMoved fleetMoved)
            return new(fleetMoved.ToX, fleetMoved.ToY);
        if (item is FleetLostAtSea lost)
            return lost.Position;
        if (item is FleetDamagedInStorm damaged)
            return damaged.Position;
        foreach (var id in battle is null ? values : [battle.DefenderId, battle.AttackerId])
        {
            var city = state.CityById(id) ?? state.Cities.FirstOrDefault(city => city.Name == id);
            if (city is not null)
                return new(city.X, city.Y);
            if (state.ArmyById(id) is { } army)
                return new(army.X, army.Y);
            if (state.FleetById(id) is { } fleet)
                return new(fleet.X, fleet.Y);
        }
        return null;
    }

    private static string Describe(GameState state, DomainEvent item, Dictionary<string, object?> values, BattleResult? battle)
    {
        if (item is PendingDiplomaticOfferAnnounced offer)
            return offer.DialogText;
        if (item is ArmyMoved army)
            return DescribeMove(state, army.NationId, "an army", new GridPoint(army.ToX, army.ToY));
        if (item is FleetMoved fleet)
            return DescribeMove(state, fleet.NationId, "a fleet", new GridPoint(fleet.ToX, fleet.ToY));
        if (battle is not null)
        {
            string Name(string id) => state.NationById(id)?.Name ?? id;
            var attacker = Name(battle.AttackerNationId);
            var defender = Name(battle.DefenderNationId);
            if (battle.Kind == BattleKind.Siege)
            {
                var city = state.CityById(battle.DefenderId)?.Name ?? battle.DefenderId;
                var outcome = battle.AttackerWon ? $"{attacker} captured {city}." : $"{city} held.";
                return $"Siege at {city} · {attacker} attacked {defender} · {outcome}";
            }
            var type = battle.Kind == BattleKind.Naval ? "Naval battle" : "Battle";
            return $"{type} · {attacker} and {defender} · {Name(battle.WinnerNationId)} won.";
        }
        if (item.IsNewsWorthy)
            return Placeholder.Replace(NewsMessageCatalog.GetTemplate(item.Kind), match =>
                values.GetValueOrDefault(match.Groups["name"].Value)?.ToString() ?? match.Value);

        var eventName = item.Kind.Split('.')[^1].Replace('-', ' ');
        var title = char.ToUpperInvariant(eventName[0]) + eventName[1..];
        var fields = values.Where(pair => pair.Value is string or int).Take(4)
            .Select(pair => $"{Words.Replace(pair.Key, " ")} {pair.Value}");
        var detail = string.Join(" · ", fields);
        return detail.Length == 0 ? title : $"{title} · {detail}";
    }

    private static string DescribeMove(GameState state, string nation, string force, GridPoint destination)
    {
        var name = state.NationById(nation)?.Name ?? nation;
        var city = MapLocations.NearbyCity(state, nation, destination);
        var place = city is null ? $"to ({destination.X}, {destination.Y})"
            : $"{((city.X, city.Y) == (destination.X, destination.Y) ? "to" : "near")} {city.Name}";
        return $"{name} moved {force} {place}.";
    }
}
