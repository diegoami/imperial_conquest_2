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

public static class TurnClock
{
    public static TurnSchedule For(
        IReadOnlyList<JournalEntry> journal,
        SeatKind? activeKind,
        CampaignTurnLimits limits,
        DateTimeOffset now)
    {
        var timeout = activeKind is { } kind ? limits.TimeoutFor(kind) : null;
        if (timeout is not { } seconds)
        {
            return new TurnSchedule(null, null, null, false);
        }

        var started = TurnStartedUtc(journal);
        if (started is not { } start)
        {
            return new TurnSchedule(null, null, null, false);
        }

        var elapsed = ElapsedSince(start, now, journal);
        var budget = TimeSpan.FromSeconds(seconds);
        if (IsPaused(journal))
        {
            return new TurnSchedule(start, null, budget - elapsed > TimeSpan.Zero ? budget - elapsed : TimeSpan.Zero, false);
        }

        var remaining = budget - elapsed;
        return remaining > TimeSpan.Zero
            ? new TurnSchedule(start, now + remaining, remaining, false)
            : new TurnSchedule(start, null, TimeSpan.Zero, true);
    }

    public static DateTimeOffset? TurnStartedUtc(IReadOnlyList<JournalEntry> journal)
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
        var paused = TimeSpan.Zero;
        DateTimeOffset? opened = null;
        foreach (var entry in journal)
        {
            if (entry.Kind == "paused")
            {
                opened = entry.TimeUtc;
            }
            else if (entry.Kind == "resumed" && opened is { } from)
            {
                paused += Overlap(from, entry.TimeUtc, start, now);
                opened = null;
            }
        }

        if (opened is { } open)
        {
            paused += Overlap(open, now, start, now);
        }

        var total = now - start;
        return total - paused > TimeSpan.Zero ? total - paused : TimeSpan.Zero;
    }

    private static TimeSpan Overlap(DateTimeOffset from, DateTimeOffset to, DateTimeOffset start, DateTimeOffset end)
    {
        var low = from > start ? from : start;
        var high = to < end ? to : end;
        return high > low ? high - low : TimeSpan.Zero;
    }
}

public sealed record CampaignTurnLimits(int? LlmSeconds, int? HumanSeconds)
{
    public static CampaignTurnLimits Default { get; } = new(600, null);

    public int? TimeoutFor(SeatKind kind) => kind switch
    {
        SeatKind.Llm => LlmSeconds,
        SeatKind.Human => HumanSeconds,
        _ => null,
    };
}
