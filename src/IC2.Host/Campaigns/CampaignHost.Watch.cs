using IC2.Engine.Cities.Capture;
using IC2.Engine.Core;
using IC2.Host.Events;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Persistence;

namespace IC2.Host.Campaigns;

/// <summary>What the host remembers about each executed line for the reads that ask what changed, live and while it replays a journal.</summary>
public sealed partial class CampaignHost
{
    private readonly Dictionary<string, (CityMark Mark, int Seq)> _cityChanges = new(StringComparer.Ordinal);

    private readonly record struct CityMark(
        string Owner, string Allegiance, int Fortification, int Loyalty, int Population, int Garrison, bool Capital, int? Defence);

    private readonly record struct LineWatch(IReadOnlyDictionary<string, IReadOnlySet<string>> Ids, HashSet<object> News);

    public TurnDigestView? TurnDigest(string nationId)
    {
        _gate.Wait();
        try
        {
            return _digests.Of(nationId, _session.State, _session.Ruleset, Seq);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The first answer to an executed order, or null when no executed order carries that key.</summary>
    public OrderOutcome? ExecutedOrder(string nationId, string requestId)
    {
        _gate.Wait();
        try
        {
            return Executed(requestId, nationId);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The seat's own orders from the journal: those that carry a key, those after a seq, or, with neither, those of its current turn
    /// (its last turn, with the order that ended it, when it is not the seat's turn).
    /// </summary>
    public SubmittedOrdersView SubmittedOrders(string nationId, int? sinceSeq, string? requestId)
    {
        JournalEntry[] journal;
        CampaignSnapshot snapshot;
        _gate.Wait();
        try
        {
            journal = _journal.ToArray();
            snapshot = Snapshot;
        }
        finally
        {
            _gate.Release();
        }

        var mine = journal.Where(entry => entry.Actor == nationId && (entry.Executed || entry.Kind == "refused"));
        var since = sinceSeq ?? 0;
        if (requestId is not null)
        {
            mine = mine.Where(entry => entry.RequestId == requestId);
        }
        else if (sinceSeq is not null)
        {
            // A refused order leaves the seq as it was, so one refused right after the seq still has that number.
            mine = mine.Where(entry => entry.Executed ? entry.Seq > since : entry.Seq >= since);
        }
        else
        {
            var ends = journal.Where(entry => entry.Actor == nationId && entry.Executed && entry.Verb == "end").Reverse();
            if (ends.Skip(snapshot.ActiveNationId == nationId ? 0 : 1).FirstOrDefault() is { } end)
            {
                since = end.Seq;
                mine = mine.Where(entry => entry.Index > end.Index);
            }
        }

        return new SubmittedOrdersView(
            snapshot.Seq,
            since,
            mine.Select(entry => new SubmittedOrder(
                entry.Seq, entry.TurnIndex, entry.RequestId, entry.Verb, entry.Line, entry.Executed, entry.Accepted == true, entry.Code,
                entry.Message)).ToArray());
    }

    private void WatchFromOpening()
    {
        _digests = SeatDigests.AtOpening(
            _session.State, _session.Ruleset, Authority.Seats.Values.Where(seat => seat.IsExternal).Select(seat => seat.NationId));
        MarkCities(0);
    }

    private LineWatch BeforeLine(string nationId, string line)
    {
        if (line == "end" && Authority.Seats.TryGetValue(nationId, out var seat) && seat.IsExternal)
        {
            _digests.Open(nationId, _session.State, _session.Ruleset, Seq);
        }

        return new LineWatch(
            Authority.Seats.Values
                .Where(external => external.IsExternal)
                .ToDictionary(external => external.NationId, external => SeatInvolvement.IdsOf(_session.State, external.NationId), StringComparer.Ordinal),
            _session.State.NewsLog.Slots.ToHashSet<object>(ReferenceEqualityComparer.Instance));
    }

    private void AfterLine(LineWatch watch)
    {
        var news = _session.State.NewsLog.Slots
            .Where(slot => !watch.News.Contains(slot))
            .Select(slot => slot.Text)
            .ToArray();
        _eventLog.Add((Seq, _lastEvents, watch.Ids, news));
        if (_eventLog.Count > EventLogCapacity)
        {
            _eventsHeldAfterSeq = _eventLog[0].Seq;
            _eventLog.RemoveAt(0);
        }

        MarkCities(Seq);
        _digests.After(Seq, _lastEvents, news, _session.State, _session.Ruleset, _session.OpenTacticalBattle is not null);
    }

    /// <summary>Supply is left out: nearly every city's supply changes every turn, and it would make every city a changed one.</summary>
    private void MarkCities(int seq)
    {
        var state = _session.State;
        foreach (var city in state.Cities)
        {
            var mark = new CityMark(
                city.Owner, city.Allegiance, city.FortificationCode, city.Loyalty, city.PopulationThousands, city.Garrison.Count,
                CapitalOwnership.IsAnyNationsCapital(state, city.Id),
                SiegeDefence.Of(state, _session.Ruleset, city, city.Owner));
            if (!_cityChanges.TryGetValue(city.Id, out var before) || before.Mark != mark)
            {
                _cityChanges[city.Id] = (mark, seq);
            }
        }
    }
}
