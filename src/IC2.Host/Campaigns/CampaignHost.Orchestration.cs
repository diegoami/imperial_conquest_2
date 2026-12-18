using IC2.Host.Orchestration;
using IC2.Host.Orders;
using IC2.Host.Persistence;

namespace IC2.Host.Campaigns;

public sealed partial class CampaignHost
{
    public const string AutoPassPrefix = "auto-pass:";

    public bool IsPaused => _paused;

    public CampaignTurnView Turns() => TurnViews.Build(CampaignId, Snapshot, Authority.Seats, Journal, TurnLimits, Clock.UtcNow);

    public IReadOnlyList<FeedEvent> Feed(int afterIndex) => FeedBuilder.From(Journal, afterIndex);

    public async Task<bool> ExpireTurnAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_broken is not null)
            {
                return false;
            }

            var snapshot = Snapshot;
            if (snapshot.IsGameOver || snapshot.IsPaused || snapshot.ActiveNationId is not { } active)
            {
                return false;
            }

            if (!Authority.Seats.TryGetValue(active, out var seat) || !seat.IsExternal)
            {
                return false;
            }

            if (!TurnClock.For(_journal, active, seat.Kind, TurnLimits, Clock.UtcNow).Expired)
            {
                return false;
            }

            var key = AutoPassPrefix + snapshot.State.Calendar.TurnIndex + ":" + active;
            if (Executed(key, active, "auto_pass") is not null)
            {
                return false;
            }

            if (Authority.RefuseAct(active, snapshot) is not null)
            {
                return false;
            }

            if (OrderGateway.TryBuild("end", null, out var line) is not null)
            {
                return false;
            }

            _ = SubmitLine(active, "end", line, key, "auto_pass");
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task PauseAsync(CancellationToken cancellationToken = default) => SetPausedAsync(true, cancellationToken);

    public Task ResumeAsync(CancellationToken cancellationToken = default) => SetPausedAsync(false, cancellationToken);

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

            Authority.Reassign(nationId, kind, TokenHash.Of(newToken));
            _snapshot = Capture();
            try
            {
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
                var reason = $"the handover of '{nationId}' could not be stored: {ex.Message}";
                Volatile.Write(ref _broken, reason);
                throw new CampaignBrokenException(CampaignId, reason);
            }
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

            Remember(new JournalEntry(
                Seq, Clock.UtcNow, paused ? "paused" : "resumed", "host", null, null, null, true, null, null,
                Snapshot.State.Calendar.TurnIndex, _stateHash, null, null));
            _paused = paused;
            _snapshot = Capture();
        }
        finally
        {
            _gate.Release();
        }
    }
}
