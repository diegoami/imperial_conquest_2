using IC2.Engine.Battle;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Recruitment;
using IC2.Host.Observation;
using IC2.Host.Persistence;

namespace IC2.Host.Campaigns;

/// <summary>
/// What happened to each external seat between its own end of turn and its next turn. A window opens with the state just before the
/// seat's turn ends and closes when the seat is active again with no battle open. The windows are written beside each checkpoint,
/// because a host that reopens from a checkpoint never sees the state the window began with.
/// </summary>
internal sealed class SeatDigests
{
    private const int MaximumLines = 100;

    private Dictionary<string, Window> _windows = new(StringComparer.Ordinal);

    public static SeatDigests AtOpening(GameState state, Ruleset ruleset, IEnumerable<string> externalNations)
    {
        var digests = new SeatDigests();
        foreach (var nationId in externalNations)
        {
            digests.Open(nationId, state, ruleset, 0);
        }

        digests.After(0, [], [], state, ruleset, battleOpen: false);
        return digests;
    }

    /// <summary>The stored windows, or none: then a seat has no digest until its next turn ends.</summary>
    public static SeatDigests Load(CampaignStore store, int seq)
    {
        var digests = new SeatDigests();
        try
        {
            if (store.ReadDigests(seq) is { } text && HostJson.DeserializeStorage<Dictionary<string, Window>>(text) is { } windows)
            {
                digests._windows = windows;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
        }

        return digests;
    }

    public void Save(CampaignStore store, int seq)
    {
        try
        {
            store.WriteDigests(seq, HostJson.SerializeStorage(_windows));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Open(string nationId, GameState state, Ruleset ruleset, int seq) =>
        _windows[nationId] = new Window(Take(nationId, state, ruleset, seq), [], [], null);

    public void After(
        int seq, IReadOnlyList<DomainEvent> events, IReadOnlyList<string> news, GameState state, Ruleset ruleset, bool battleOpen)
    {
        foreach (var (nationId, window) in _windows.ToArray())
        {
            if (window.Closed is not null)
            {
                continue;
            }

            Add(window.News, news.Where(text => !string.IsNullOrWhiteSpace(text)));
            Add(window.Battles, events.OfType<BattleResolved>()
                .Select(resolved => resolved.Result)
                .Where(result => result.AttackerNationId == nationId || result.DefenderNationId == nationId)
                .Select(result => new DigestBattle(
                    seq, result.Kind.ToString().ToLowerInvariant(), result.AttackerId, result.AttackerNationId,
                    result.DefenderId, result.DefenderNationId, result.AttackerPower, result.DefenderPower, result.WinnerNationId)));
            if (state.ActiveNationId == nationId && !battleOpen)
            {
                _windows[nationId] = window with { Closed = Compare(nationId, window, state, ruleset, seq, complete: true) };
            }
        }
    }

    public TurnDigestView? Of(string nationId, GameState state, Ruleset ruleset, int seq) =>
        !_windows.TryGetValue(nationId, out var window) ? null
        : window.Closed ?? Compare(nationId, window, state, ruleset, seq, complete: false);

    private static void Add<T>(List<T> list, IEnumerable<T> items)
    {
        list.AddRange(items);
        if (list.Count > MaximumLines)
        {
            list.RemoveRange(0, list.Count - MaximumLines);
        }
    }

    private static Mark Take(string nationId, GameState state, Ruleset ruleset, int seq)
    {
        var nation = state.NationById(nationId);
        return new Mark(
            seq,
            state.Calendar.TurnIndex,
            nation?.Treasury ?? 0,
            nation?.Unity ?? 0,
            state.Cities.ToDictionary(city => city.Id, city => city.Owner, StringComparer.Ordinal),
            state.Armies.Where(army => army.Nation == nationId)
                .ToDictionary(army => army.Id, army => new ForceMark(army.X, army.Y, army.TotalTroops, army.Morale), StringComparer.Ordinal),
            state.Fleets.Where(fleet => fleet.Nation == nationId && !fleet.IsUnderConstruction)
                .ToDictionary(fleet => fleet.Id, fleet => new ForceMark(fleet.X, fleet.Y, fleet.Ships, fleet.ConditionPercent), StringComparer.Ordinal),
            state.Nations.Where(other => other.Id != nationId)
                .ToDictionary(other => other.Id, other => ReadViews.RelationTo(state, ruleset, nationId, other.Id) ?? "none", StringComparer.Ordinal),
            state.Nations.Where(other => other.Eliminated).Select(other => other.Id).ToArray());
    }

    private static TurnDigestView Compare(string nationId, Window window, GameState state, Ruleset ruleset, int seq, bool complete)
    {
        var from = window.From;
        var to = Take(nationId, state, ruleset, seq);
        var nation = state.NationById(nationId);
        return new TurnDigestView(
            from.Seq,
            to.Seq,
            from.TurnIndex,
            to.TurnIndex,
            complete,
            new NumberChange(from.Treasury, to.Treasury),
            new NumberChange(from.Unity, to.Unity),
            new NumberChange(from.CityOwners.Values.Count(owner => owner == nationId), to.CityOwners.Values.Count(owner => owner == nationId)),
            to.CityOwners
                .Where(city => from.CityOwners.TryGetValue(city.Key, out var owner) && owner != city.Value)
                .OrderBy(city => city.Key, StringComparer.Ordinal)
                .Select(city => new CityOwnerChange(city.Key, from.CityOwners[city.Key], city.Value))
                .ToArray(),
            window.Battles.ToArray(),
            Forces(from.Armies, to.Armies),
            Forces(from.Fleets, to.Fleets),
            to.Relations
                .Where(relation => from.Relations.TryGetValue(relation.Key, out var before) && before != relation.Value)
                .OrderBy(relation => relation.Key, StringComparer.Ordinal)
                .Select(relation => new RelationChange(relation.Key, from.Relations[relation.Key], relation.Value))
                .ToArray(),
            nation is null
                ? []
                : nation.RecruitmentSlots
                    .Select((slot, index) => (slot, index))
                    .Where(entry => MobilizationReadiness.IsReady(
                        entry.slot.StateCode, nation.Control, ruleset.Recruitment, ruleset.Flags.SeatAsymmetry))
                    .Select(entry => entry.index)
                    .ToArray(),
            to.Eliminated.Except(from.Eliminated, StringComparer.Ordinal).ToArray(),
            window.News.ToArray());
    }

    private static ForceChange[] Forces(IReadOnlyDictionary<string, ForceMark> from, IReadOnlyDictionary<string, ForceMark> to) =>
        from.Keys.Union(to.Keys, StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => new ForceChange(id, from.GetValueOrDefault(id), to.GetValueOrDefault(id)))
            .Where(change => change.From != change.To)
            .ToArray();

    internal sealed record Mark(
        int Seq,
        int TurnIndex,
        int Treasury,
        int Unity,
        Dictionary<string, string> CityOwners,
        Dictionary<string, ForceMark> Armies,
        Dictionary<string, ForceMark> Fleets,
        Dictionary<string, string> Relations,
        IReadOnlyList<string> Eliminated);

    internal sealed record Window(Mark From, List<DigestBattle> Battles, List<string> News, TurnDigestView? Closed);
}
