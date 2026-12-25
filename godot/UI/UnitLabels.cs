using System.Globalization;
using System.Text.RegularExpressions;
using IC2.Engine.Model;

namespace IC2.Slice.UI;

/// <summary>
/// Player-facing names and fresh ids for armies and fleets. Saved ids remain stable and are what
/// commands and saves carry; the player reads the nation's armies as Army-1, Army-2, ... and its
/// fleets as Fleet-1, Fleet-2, ... in table order. A not-yet-created entity is numbered as the next
/// one after its nation's current count, so a split's caption does not change when its preview is
/// staged.
/// </summary>
public static class UnitLabels
{
    public static string Army(GameState? state, string armyId, string? nationId = null)
    {
        ArgumentNullException.ThrowIfNullOrEmpty(armyId);
        if (state is not null && state.ArmyById(armyId) is { } army)
        {
            return Numbered(state.Armies, a => a.Nation, a => a.Id, army.Nation, armyId, "Army");
        }

        return Numbered(state?.Armies, a => a.Nation, a => a.Id, nationId, armyId, "Army");
    }

    public static string Fleet(GameState? state, string fleetId, string? nationId = null)
    {
        ArgumentNullException.ThrowIfNullOrEmpty(fleetId);
        if (state is not null && state.FleetById(fleetId) is { } fleet)
        {
            return Numbered(state.Fleets, f => f.Nation, f => f.Id, fleet.Nation, fleetId, "Fleet");
        }

        return Numbered(state?.Fleets, f => f.Nation, f => f.Id, nationId, fleetId, "Fleet");
    }

    /// <summary>The next unused simple numbered army id: <c>army-1</c>, <c>army-2</c>, ...</summary>
    public static string NextArmyId(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        for (var number = 1; ; number++)
        {
            var candidate = $"army-{number.ToString(CultureInfo.InvariantCulture)}";
            if (state.ArmyById(candidate) is null)
            {
                return candidate;
            }
        }
    }

    /// <summary>The next unused simple numbered fleet id: <c>fleet-1</c>, <c>fleet-2</c>, ...</summary>
    public static string NextFleetId(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        for (var number = 1; ; number++)
        {
            var candidate = $"fleet-{number.ToString(CultureInfo.InvariantCulture)}";
            if (state.FleetById(candidate) is null)
            {
                return candidate;
            }
        }
    }

    private static string Numbered<T>(
        IEnumerable<T>? items, Func<T, string> nationOf, Func<T, string> idOf,
        string? nationId, string id, string noun)
    {
        if (items is not null && nationId is not null)
        {
            var list = items.Where(item => string.Equals(nationOf(item), nationId, StringComparison.Ordinal)).ToList();
            var index = list.FindIndex(item => string.Equals(idOf(item), id, StringComparison.Ordinal));
            if (index >= 0)
            {
                return $"{noun}-{(index + 1).ToString(CultureInfo.InvariantCulture)}";
            }

            // A new entity is appended to its nation's table; number it next.
            var match = NumberInId(id, noun);
            if (match is not null && match.Value > 0)
            {
                return $"{noun}-{(list.Count + 1).ToString(CultureInfo.InvariantCulture)}";
            }
        }

        var trailing = NumberInId(id, noun);
        if (trailing is not null)
        {
            return $"{noun}-{trailing.Value.ToString(CultureInfo.InvariantCulture)}";
        }

        return $"{noun} {id}";
    }

    private static int? NumberInId(string id, string noun)
    {
        var match = Regex.Match(id, $@"(?:^|-){Regex.Escape(noun.ToLowerInvariant())}-(\d+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }
}
