using System.Collections.Concurrent;
using System.Reflection;
using IC2.Engine.Core;
using IC2.Engine.Model;

namespace IC2.Host.Events;

public static class SeatInvolvement
{
    private static readonly HashSet<string> IdNames = new(StringComparer.Ordinal)
    {
        "Nation", "Owner", "NewOwner", "OldOwner", "AttackerNation", "DefenderNation", "Winner", "Loser", "A", "B",
    };

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> IdProperties = new();

    public static IReadOnlySet<string> IdsOf(GameState state, string nationId)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal) { nationId };
        foreach (var army in state.Armies.Where(army => army.Nation == nationId))
        {
            ids.Add(army.Id);
        }

        foreach (var fleet in state.Fleets.Where(fleet => fleet.Nation == nationId))
        {
            ids.Add(fleet.Id);
        }

        foreach (var city in state.Cities.Where(city => city.Owner == nationId))
        {
            ids.Add(city.Id);
        }

        return ids;
    }

    public static bool Involves(DomainEvent domainEvent, IReadOnlySet<string> ids)
    {
        var properties = IdProperties.GetOrAdd(
            domainEvent.GetType(),
            type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.PropertyType == typeof(string)
                    && (property.Name.EndsWith("Id", StringComparison.Ordinal) || IdNames.Contains(property.Name)))
                .ToArray());

        foreach (var property in properties)
        {
            if (property.GetValue(domainEvent) is string text && ids.Contains(text))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<string> Kinds(IEnumerable<DomainEvent> events, IReadOnlySet<string> ids) =>
        events.Where(domainEvent => Involves(domainEvent, ids)).Select(domainEvent => domainEvent.Kind).ToArray();
}
