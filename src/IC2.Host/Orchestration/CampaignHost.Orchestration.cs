using IC2.Host.Orchestration;
using IC2.Host.Persistence;

namespace IC2.Host.Campaigns;

public sealed partial class CampaignHost
{
    public bool IsPaused => _paused;

    public CampaignTurnView Turns() => TurnViews.Build(CampaignId, Snapshot, Authority.Seats, Journal, TurnLimits, Clock.UtcNow);

    public IReadOnlyList<FeedEvent> Feed(int afterSeq) => Orchestration.Feed.From(Journal, afterSeq);

    public async Task<bool> ExpireTurnAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = Snapshot;
            if (snapshot.IsGameOver || snapshot.IsPaused || snapshot.ActiveNationId is not { } active)
            {
                return false;
            }

            if (!Authority.Seats.TryGetValue(active, out var seat) || !seat.IsExternal)
            {
                return false;
            }

            var schedule = TurnClock.For(_journal, seat.Kind, TurnLimits, Clock.UtcNow);
            if (!schedule.Expired)
            {
                return false;
            }

            var key = $"auto-pass:{snapshot.State.Calendar.TurnIndex}:{active}";
            if (Executed(key, active) is not null)
            {
                return false;
            }

            if (Authority.RefuseAct(active, snapshot) is { } refusal)
            {
                _ = Refused(active, "end", key, refusal);
                return false;
            }

            _ = SubmitLine(active, "end", "end", key, "auto_pass");
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PauseAsync(CancellationToken cancellationToken = default) => await SetPausedAsync(true, cancellationToken).ConfigureAwait(false);

    public async Task ResumeAsync(CancellationToken cancellationToken = default) => await SetPausedAsync(false, cancellationToken).ConfigureAwait(false);

    public async Task HandOverSeatAsync(
        string nationId,
        SeatKind kind,
        string newToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newToken);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            var hash = TokenHash.Of(newToken);
            Authority.Reassign(nationId, kind, hash);
            _record = _record with
            {
                Seats = Authority.Seats.ToDictionary(pair => pair.Key, pair => pair.Value.Kind, StringComparer.Ordinal),
                TokenHashes = Authority.TokenHashes,
            };
            if (_store is not null)
            {
                _store.WriteRecord(_record);
            }

            Remember(new JournalEntry(
                Seq, Clock.UtcNow, "seat_handed_over", nationId, null, null, null, true, kind.ToString().ToLowerInvariant(), null,
                Snapshot.State.Calendar.TurnIndex, _stateHash, null, null));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Volatile.Write(ref _broken, $"the journal could not be written: {ex.Message}");
            throw new CampaignBrokenException(CampaignId, $"the journal could not be written: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SetPausedAsync(bool paused, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            if (_paused == paused)
            {
                return;
            }

            _paused = paused;
            _snapshot = Capture();
            Remember(new JournalEntry(
                Seq, Clock.UtcNow, paused ? "paused" : "resumed", "host", null, null, null, true, null, null,
                Snapshot.State.Calendar.TurnIndex, _stateHash, null, null));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Volatile.Write(ref _broken, $"the journal could not be written: {ex.Message}");
            throw new CampaignBrokenException(CampaignId, $"the journal could not be written: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }
}
