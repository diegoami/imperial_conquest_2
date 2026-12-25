using System.Globalization;
using System.Text.RegularExpressions;
using IC2.Engine.Import;
using IC2.Engine.Model;

namespace IC2.Slice.UI;

/// <summary>
/// Player-facing names and fresh ids for armies and fleets. Saved ids remain stable and are what
/// commands and saves carry. Labels derive from the id's own trailing number so a surviving fleet keeps
/// its name when another fleet disappears (Army-1, Army-2, ... and Fleet-1, Fleet-2, ...); a label that
/// would repeat across nations is qualified with the nation name (&quot;Rome Army-1&quot;). Original-world
/// ids are zero-based (<c>army-0</c> is Army-1), while authored-world ids already start at 1. Non-numbered
/// ids such as the Italy campaigns' <c>army-rome</c> / <c>fleet-etruria</c> become &quot;Army of Rome&quot; /
/// &quot;Fleet of Etruria&quot; instead of repeating the raw id. A not-yet-created entity uses the number its
/// candidate id will carry, so its caption does not change when staged.
/// The engine AI's own id minting stays internal; labels ignore the id scheme and read its trailing number.
/// </summary>
public static class UnitLabels
{
    public static string Army(GameState? state, string armyId, string? nationId = null) =>
        Label(state, armyId, "Army", isFleet: false, nationId);

    public static string Fleet(GameState? state, string fleetId, string? nationId = null) =>
        Label(state, fleetId, "Fleet", isFleet: true, nationId);

    /// <summary>Replaces raw army/fleet ids in an engine message with their player-facing labels.</summary>
    public static string Readable(GameState? state, string text)
    {
        if (state is null || string.IsNullOrEmpty(text))
        {
            return text;
        }

        var pairs = state.Armies.Select(a => (a.Id, Label: Army(state, a.Id)))
            .Concat(state.Fleets.Select(f => (f.Id, Label: Fleet(state, f.Id))))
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

    private static string Label(GameState? state, string id, string noun, bool isFleet, string? nationId)
    {
        ArgumentNullException.ThrowIfNullOrEmpty(id);
        var ownerNation = nationId
            ?? (isFleet ? state?.FleetById(id)?.Nation : state?.ArmyById(id)?.Nation);
        var label = BaseLabel(state, id, noun);

        if (state is not null)
        {
            var ids = isFleet ? state.Fleets.Select(f => f.Id) : state.Armies.Select(a => a.Id);
            var repeated = false;
            foreach (var otherId in ids)
            {
                if (!string.Equals(otherId, id, StringComparison.Ordinal)
                    && string.Equals(BaseLabel(state, otherId, noun), label, StringComparison.Ordinal))
                {
                    repeated = true;
                    break;
                }
            }

            if (repeated && NationName(state, ownerNation) is { } nationName)
            {
                return $"{nationName} {label}";
            }
        }

        return label;
    }

    private static string BaseLabel(GameState? state, string id, string noun)
    {
        if (TrailingNumber(id) is { } number)
        {
            var display = NormalizedNumber(state, id, number, noun.ToLowerInvariant());
            return $"{noun}-{display.ToString(CultureInfo.InvariantCulture)}";
        }

        var prefix = noun.ToLowerInvariant() + "-";
        if (id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && id.Length > prefix.Length)
        {
            var suffix = id[prefix.Length..];
            if (state?.NationById(suffix) is { } named)
            {
                return $"{noun} of {named.Name}";
            }

            return $"{noun} {suffix}";
        }

        return $"{noun} {id}";
    }

    private static string? NationName(GameState state, string? nationId) =>
        nationId is null ? null : state.NationById(nationId)?.Name ?? nationId;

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
