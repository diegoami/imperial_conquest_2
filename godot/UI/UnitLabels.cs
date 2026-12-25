using System.Globalization;
using System.Text.RegularExpressions;
using IC2.Engine.Import;
using IC2.Engine.Model;

namespace IC2.Slice.UI;

/// <summary>
/// Player-facing names and fresh ids for armies and fleets. Saved ids remain stable and are what
/// commands and saves carry; labels derive from the id's own trailing number so a surviving fleet keeps
/// its name when another fleet disappears (Army-1, Army-2, ... and Fleet-1, Fleet-2, ...). Original-world
/// ids are zero-based (<c>army-0</c> is Army-1), while authored-world ids already start at 1. A not-yet-created
/// entity uses the number its candidate id will carry, so its caption does not change when staged.
/// The engine AI's own id minting stays internal; labels ignore the id scheme and read its trailing number.
/// </summary>
public static class UnitLabels
{
    public static string Army(GameState? state, string armyId, string? nationId = null) =>
        Label(state, armyId, "Army");

    public static string Fleet(GameState? state, string fleetId, string? nationId = null) =>
        Label(state, fleetId, "Fleet");

    /// <summary>Replaces raw army/fleet ids in an engine message with their player-facing labels.</summary>
    public static string Readable(GameState? state, string text)
    {
        if (state is null || string.IsNullOrEmpty(text))
        {
            return text;
        }

        var pairs = state.Armies.Select(a => (a.Id, Label: $"{Army(state, a.Id)}"))
            .Concat(state.Fleets.Select(f => (f.Id, Label: $"{Fleet(state, f.Id)}")))
            .OrderByDescending(p => p.Id.Length);
        foreach (var (id, label) in pairs)
        {
            if (text.Contains(id, StringComparison.Ordinal))
            {
                text = text.Replace(id, label, StringComparison.Ordinal);
            }
        }

        return text;
    }

    /// <summary>The next unused simple numbered army id: <c>army-1</c>, <c>army-2</c>, ... (or zero-based in the original world).</summary>
    public static string NextArmyId(GameState state) => NextId(state, isFleet: false);

    /// <summary>The next unused simple numbered fleet id: <c>fleet-1</c>, <c>fleet-2</c>, ... (or zero-based in the original world).</summary>
    public static string NextFleetId(GameState state) => NextId(state, isFleet: true);

    private static string NextId(GameState state, bool isFleet)
    {
        ArgumentNullException.ThrowIfNull(state);
        var noun = isFleet ? "fleet" : "army";
        var usedNumbers = new HashSet<int>();
        foreach (var id in isFleet ? state.Fleets.Select(f => f.Id) : state.Armies.Select(a => a.Id))
        {
            if (TrailingNumber(id) is { } number)
            {
                usedNumbers.Add(NormalizedNumber(state, id, number, noun));
            }
        }

        for (var number = 1; ; number++)
        {
            var candidate = $"{noun}-{number.ToString(CultureInfo.InvariantCulture)}";
            if (usedNumbers.Contains(NormalizedNumber(state, candidate, number, noun)))
            {
                continue;
            }

            var exists = isFleet ? state.FleetById(candidate) is not null : state.ArmyById(candidate) is not null;
            if (!exists)
            {
                return candidate;
            }
        }
    }

    private static string Label(GameState? state, string id, string noun)
    {
        ArgumentNullException.ThrowIfNullOrEmpty(id);
        if (TrailingNumber(id) is { } number)
        {
            var display = NormalizedNumber(state, id, number, noun.ToLowerInvariant());
            return $"{noun}-{display.ToString(CultureInfo.InvariantCulture)}";
        }

        return $"{noun} {id}";
    }

    private static bool IsOriginalWorld(GameState? state) =>
        state is not null
        && string.Equals(state.WorldId, OriginalSaveImporter.RequiredWorldId, StringComparison.Ordinal);

    private static int NormalizedNumber(GameState? state, string id, int number, string noun)
    {
        // The original world's table ids are zero-based (army-0 is the first army); authored-world ids
        // and new split/build/mobilize ids are one-based.
        var standalone = IsStandaloneNumbered(id, noun);
        return IsOriginalWorld(state) && standalone ? number + 1 : number;
    }

    private static bool IsStandaloneNumbered(string id, string noun)
    {
        var prefix = noun.ToLowerInvariant() + "-";
        if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || id.Length == prefix.Length)
        {
            return false;
        }

        for (var i = prefix.Length; i < id.Length; i++)
        {
            if (!char.IsDigit(id[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static int? TrailingNumber(string id)
    {
        var match = Regex.Match(id, @"(?:^|-)(?:army|fleet)-(\d+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }
}
