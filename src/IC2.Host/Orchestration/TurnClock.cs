using IC2.Host.Campaigns;
using IC2.Host.Persistence;

namespace IC2.Host.Orchestration;

public interface IHostClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemHostClock : IHostClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class ManualHostClock(DateTimeOffset now) : IHostClock
{
    public DateTimeOffset UtcNow { get; set; } = now;

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}

public sealed record TurnSchedule(DateTimeOffset? TurnStartedUtc, DateTimeOffset? DeadlineUtc, TimeSpan? Remaining, bool Expired);

public sealed record CampaignTurnLimits(int? LlmSeconds, int? HumanSeconds)
{
    public const int MinimumSeconds = 1;

    public int? TimeoutFor(SeatKind kind) => kind switch
    {
        SeatKind.Llm => LlmSeconds,
        SeatKind.Human => HumanSeconds,
        _ => null,
    };

    public static void Validate(int? seconds, string name)
    {
        if (seconds is { } value && value < MinimumSeconds)
        {
            throw new ArgumentOutOfRangeException(name, $"A turn timeout is at least {MinimumSeconds} second, or null for none.");
        }
    }
}

public static class TurnClock
{
    public static TurnSchedule For(
        IReadOnlyList<JournalEntry> journal,
        string? activeSeat,
        SeatKind? activeKind,
        CampaignTurnLimits limits,
        DateTimeOffset now)
    {
        var timeout = activeKind is { } kind ? limits.TimeoutFor(kind) : null;
        if (timeout is not { } seconds)
        {
            return new TurnSchedule(null, null, null, false);
        }

        var started = TurnStartedUtc(journal, activeSeat);
        if (started is not { } start)
        {
            return new TurnSchedule(null, null, null, false);
        }

        var elapsed = ElapsedSince(start, now, journal);
        var budget = TimeSpan.FromSeconds(seconds);
        if (IsPaused(journal) || BattleOpen(journal))
        {
            var remaining = budget - elapsed;
            return new TurnSchedule(start, null, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, false);
        }

        var left = budget - elapsed;
        return left > TimeSpan.Zero
            ? new TurnSchedule(start, now + left, left, false)
            : new TurnSchedule(start, null, TimeSpan.Zero, true);
    }

    public static bool BattleOpen(IReadOnlyList<JournalEntry> journal)
    {
        var open = false;
        foreach (var entry in journal)
        {
            open = entry.BattleOpen ?? open;
        }

        return open;
    }

    public static DateTimeOffset? TurnStartedUtc(IReadOnlyList<JournalEntry> journal, string? activeSeat)
    {
        for (var index = journal.Count - 1; index >= 0; index--)
        {
            var entry = journal[index];
            if (entry.Kind == "campaign_started")
            {
                return entry.TimeUtc;
            }

            if (entry is { Executed: true, Verb: "end" })
            {
                return entry.TimeUtc;
            }

            if (entry.Kind == "seat_handed_over" && entry.Actor == activeSeat)
            {
                return entry.TimeUtc;
            }
        }

        return journal.Count > 0 ? journal[0].TimeUtc : null;
    }

    public static bool IsPaused(IReadOnlyList<JournalEntry> journal)
    {
        DateTimeOffset? opened = null;
        foreach (var entry in journal)
        {
            if (entry.Kind == "paused")
            {
                opened = entry.TimeUtc;
            }
            else if (entry.Kind == "resumed" && opened is not null)
            {
                opened = null;
            }
        }

        return opened is not null;
    }

    private static TimeSpan ElapsedSince(DateTimeOffset start, DateTimeOffset now, IReadOnlyList<JournalEntry> journal)
    {
        var paused = Suspended(start, now, journal, entry => entry.Kind == "paused", entry => entry.Kind == "resumed")
            + Suspended(start, now, journal, entry => entry.BattleOpen == true, entry => entry.BattleOpen == false);
        var total = now - start;
        return total - paused > TimeSpan.Zero ? total - paused : TimeSpan.Zero;
    }

    private static TimeSpan Suspended(
        DateTimeOffset start, DateTimeOffset now, IReadOnlyList<JournalEntry> journal, Func<JournalEntry, bool> opens, Func<JournalEntry, bool> closes)
    {
        var span = TimeSpan.Zero;
        DateTimeOffset? opened = null;
        foreach (var entry in journal)
        {
            if (opens(entry))
            {
                opened = entry.TimeUtc;
            }
            else if (opened is { } from && closes(entry))
            {
                span += Overlap(from, entry.TimeUtc, start, now);
                opened = null;
            }
        }

        return opened is { } open ? span + Overlap(open, now, start, now) : span;
    }

    private static TimeSpan Overlap(DateTimeOffset from, DateTimeOffset to, DateTimeOffset start, DateTimeOffset end)
    {
        var low = from > start ? from : start;
        var high = to < end ? to : end;
        return high > low ? high - low : TimeSpan.Zero;
    }
}
