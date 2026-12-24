using IC2.Host.Authority;
using IC2.Host.Campaigns;
using IC2.Host.Persistence;

namespace IC2.Host.Orchestration;

public enum SeatPhase
{
    Waiting,
    Active,
    Passed,
    TimedOut,
    Computer,
    Fallen,
    Finished,
    InBattle,
}

public sealed record SeatTurnView(
    string NationId,
    string Name,
    SeatKind Kind,
    SeatPhase Phase,
    DateTimeOffset? TurnStartedUtc,
    DateTimeOffset? DeadlineUtc,
    double? RemainingSeconds);

public sealed record CampaignTurnView(
    string CampaignId,
    int Seq,
    bool IsPaused,
    bool IsGameOver,
    string? ActiveNationId,
    DateTimeOffset ClockUtc,
    int? LlmTurnTimeoutSeconds,
    int? HumanTurnTimeoutSeconds,
    IReadOnlyList<SeatTurnView> Seats);

public sealed record FeedEvent(int Index, int Seq, DateTimeOffset TimeUtc, string Kind, string Actor, IReadOnlyDictionary<string, string> Data);

public static class TurnViews
{
    public static CampaignTurnView Build(
        string campaignId,
        CampaignSnapshot snapshot,
        IReadOnlyDictionary<string, SeatAssignment> seats,
        IReadOnlyList<JournalEntry> journal,
        CampaignTurnLimits limits,
        DateTimeOffset now)
    {
        var active = snapshot.ActiveNationId;
        var activeKind = active is not null && seats.TryGetValue(active, out var activeSeat) ? activeSeat.Kind : (SeatKind?)null;
        var schedule = TurnClock.For(journal, active, activeKind, limits, now);
        var lastEnd = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var entry in journal)
        {
            if (entry is { Executed: true, Verb: "end" })
            {
                lastEnd[entry.Actor] = entry.Kind == "auto_pass";
            }
        }

        var views = new List<SeatTurnView>();
        foreach (var (nationId, seat) in seats.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var state = snapshot.Seats.TryGetValue(nationId, out var found) ? found : null;
            SeatPhase phase;
            if (snapshot.IsGameOver && seat.IsExternal && state is { HasFallen: false })
            {
                phase = SeatPhase.Finished;
            }
            else if (!seat.IsExternal)
            {
                phase = SeatPhase.Computer;
            }
            else if (state is null || state.HasFallen)
            {
                phase = SeatPhase.Fallen;
            }
            else if (snapshot.OpenBattle is { } open && !open.ComputerGeneral[open.SideToMove] && SeatAuthority.NationOf(open, open.SideToMove) == nationId)
            {
                phase = SeatPhase.InBattle;
            }
            else if (nationId == active)
            {
                phase = SeatPhase.Active;
            }
            else
            {
                phase = lastEnd.TryGetValue(nationId, out var timedOut)
                    ? (timedOut ? SeatPhase.TimedOut : SeatPhase.Passed)
                    : SeatPhase.Waiting;
            }

            var isActive = nationId == active;
            views.Add(new SeatTurnView(
                nationId,
                snapshot.State.NationById(nationId)?.Name ?? nationId,
                seat.Kind,
                phase,
                isActive ? schedule.TurnStartedUtc : null,
                isActive ? schedule.DeadlineUtc : null,
                isActive ? schedule.Remaining is { } remaining ? Math.Max(0, remaining.TotalSeconds) : null : null));
        }

        return new CampaignTurnView(
            campaignId,
            snapshot.Seq,
            snapshot.IsPaused,
            snapshot.IsGameOver,
            active,
            now,
            limits.LlmSeconds,
            limits.HumanSeconds,
            views);
    }
}

public static class FeedBuilder
{
    private sealed class Cursor
    {
        public string? Active { get; set; }

        public HashSet<string> Fallen { get; set; } = new(StringComparer.Ordinal);

        public bool GameOver { get; set; }

        public string? ToMove { get; set; }

        public void Observe(JournalEntry entry)
        {
            Active = entry.ActiveNationId ?? Active;
            Fallen = new HashSet<string>(entry.FallenSeats ?? Array.Empty<string>(), StringComparer.Ordinal);
            GameOver = entry.GameOver == true || GameOver;
            if (entry.BattleOpen == false)
            {
                ToMove = null;
            }

            ToMove = entry.BattleToMove ?? ToMove;
        }
    }

    public static IReadOnlyList<FeedEvent> From(IReadOnlyList<JournalEntry> journal, int afterIndex)
    {
        var cursor = new Cursor();
        foreach (var entry in journal.Where(entry => entry.Index <= afterIndex))
        {
            cursor.Observe(entry);
        }

        var events = new List<FeedEvent>();
        foreach (var entry in journal.Where(entry => entry.Index > afterIndex))
        {
            Add(events, entry, cursor);
            cursor.Observe(entry);
        }

        return events;
    }

    private static void Add(List<FeedEvent> events, JournalEntry entry, Cursor cursor)
    {
        var active = entry.ActiveNationId;
        var fallen = entry.FallenSeats ?? Array.Empty<string>();
        switch (entry.Kind)
        {
            case "campaign_started":
                events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "campaign_started", "host", Data()));
                break;
            case "order":
            case "auto_pass":
                if (entry.Verb == "battle")
                {
                    break;
                }

                if (entry.Verb == "end")
                {
                    events.Add(new FeedEvent(
                        entry.Index, entry.Seq, entry.TimeUtc, entry.Kind == "auto_pass" ? "auto_pass" : "turn_ended", entry.Actor,
                        Data(("line", entry.Line))));
                }
                else
                {
                    events.Add(new FeedEvent(
                        entry.Index, entry.Seq, entry.TimeUtc, entry.Accepted == true ? "order" : "order_rejected", entry.Actor,
                        Data(("verb", entry.Verb), ("line", entry.Line), ("code", entry.Code), ("message", entry.Message))));
                }

                if (entry.ComputerSeatsPlayed is { Count: > 0 } played)
                {
                    events.Add(new FeedEvent(
                        entry.Index, entry.Seq, entry.TimeUtc, "computer_seats_played", "host", Data(("seats", string.Join(',', played)))));
                }

                break;
            case "system_order":
                events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "battle_general", entry.Actor, Data(("line", entry.Line), ("code", entry.Code), ("message", entry.Message))));
                break;
            case "refused":
                events.Add(new FeedEvent(
                    entry.Index, entry.Seq, entry.TimeUtc, "order_refused", entry.Actor,
                    Data(("verb", entry.Verb), ("code", entry.Code), ("message", entry.Message))));
                break;
            case "checkpoint":
                events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "checkpoint", "host", Data(("file", entry.File))));
                break;
            case "checkpoint_refused":
                events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "checkpoint_refused", "host", Data(("message", entry.Message))));
                break;
            case "paused":
            case "resumed":
                events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, entry.Kind, "host", Data()));
                break;
            case "seat_handed_over":
                events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "seat_handed_over", entry.Actor, Data(("kind", entry.Code))));
                break;
        }

        if (entry.Verb == "battle" && entry.Kind == "order")
        {
            var action = entry.Line?.Split(' ').Skip(1).ToArray() is { Length: > 0 } tokens ? tokens[0] : null;
            events.Add(new FeedEvent(
                entry.Index, entry.Seq, entry.TimeUtc, "battle_order", entry.Actor,
                Data(("action", action), ("line", entry.Line), ("code", entry.Code), ("message", entry.Message))));
        }

        if (entry.BattleOpen == true)
        {
            events.Add(new FeedEvent(
                entry.Index, entry.Seq, entry.TimeUtc, "battle_opened", entry.Verb == "end" ? "host" : entry.Actor,
                Data(("verb", entry.Verb), ("line", entry.Line), ("to_move", entry.BattleToMove))));
        }

        if (entry.BattleToMove is { } toMove && toMove != cursor.ToMove)
        {
            events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "battle_to_move", toMove, Data()));
        }

        if (entry.BattleReport is { } report)
        {
            events.Add(new FeedEvent(
                entry.Index, entry.Seq, entry.TimeUtc, "battle_ended", "host", Data(("report", string.Join(" | ", report)))));
        }

        foreach (var seat in fallen.Where(seat => !cursor.Fallen.Contains(seat)))
        {
            events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "seat_fallen", seat, Data()));
        }

        var ended = entry.GameOver == true && !cursor.GameOver;
        if (ended)
        {
            events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "campaign_ended", "host", Data()));
        }

        var turnEnded = entry is { Executed: true, Verb: "end" } && entry.GameOver != true;
        if (active is not null && (turnEnded || active != cursor.Active) && !cursor.GameOver && !ended)
        {
            events.Add(new FeedEvent(entry.Index, entry.Seq, entry.TimeUtc, "turn_started", active, Data()));
        }
    }

    private static IReadOnlyDictionary<string, string> Data(params (string Key, string? Value)[] pairs)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in pairs)
        {
            if (value is not null)
            {
                data[key] = value;
            }
        }

        return data;
    }
}
