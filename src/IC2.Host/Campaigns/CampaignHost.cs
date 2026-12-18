using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host.Authority;
using IC2.Host.Events;
using IC2.Host.Orders;
using IC2.Host.Persistence;

namespace IC2.Host.Campaigns;

public sealed partial class CampaignHost
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<string> _lines = new();
    private readonly List<JournalEntry> _journal = new();
    private readonly List<(int Seq, IReadOnlyList<DomainEvent> Events, IReadOnlyDictionary<string, IReadOnlySet<string>> Watched, IReadOnlyList<string> News)>
        _eventLog = new();
    private readonly GameSession _session;
    private readonly CampaignStore? _store;
    private readonly IReadOnlyDictionary<string, string> _seatTokens;
    private readonly CampaignRecord _record;
    private IReadOnlyList<DomainEvent> _lastEvents = Array.Empty<DomainEvent>();
    private volatile CampaignSnapshot _snapshot;
    private string _stateHash;

    private CampaignHost(
        string campaignId,
        CampaignOptions options,
        GameSession session,
        IReadOnlyDictionary<string, SeatAssignment> seats,
        IReadOnlyDictionary<string, string> seatTokens,
        CampaignStore? store,
        CampaignRecord record)
    {
        CampaignId = campaignId;
        Options = options;
        _session = session;
        _store = store;
        _seatTokens = seatTokens;
        _record = record;
        Authority = new SeatAuthority(seats, seatTokens);
        _session.EventsPublished += batch => _lastEvents = batch;
        _stateHash = GameStateHash.Compute(session.State);
        _snapshot = Capture();
    }

    public string CampaignId { get; }

    public CampaignOptions Options { get; }

    public SeatAuthority Authority { get; }

    public IReadOnlyList<string> OpeningLines { get; private set; } = Array.Empty<string>();

    public int Seq { get; private set; }

    public CampaignSnapshot Snapshot => _snapshot;

    public string StateHash => _stateHash;

    public IReadOnlyList<JournalEntry> Journal => _journal;

    public int? RecoveredFromSeq { get; private set; }

    public int? TruncatedAfterSeq { get; private set; }

    public IReadOnlyList<(int Seq, string StateHash)> RecoveryTrace { get; private set; } = Array.Empty<(int Seq, string StateHash)>();

    public IReadOnlyList<string> SubmittedLines
    {
        get
        {
            _gate.Wait();
            try
            {
                return _lines.ToArray();
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    public CampaignInfo Info
    {
        get
        {
            var snapshot = Snapshot;
            return new CampaignInfo(
                CampaignId,
                snapshot.State.ScenarioId,
                Authority.Seats.ToDictionary(pair => pair.Key, pair => pair.Value.Kind, StringComparer.Ordinal),
                snapshot.State.Calendar.TurnIndex,
                snapshot.ActiveNationId,
                snapshot.IsGameOver);
        }
    }

    public CampaignRecord Record()
    {
        _gate.Wait();
        try
        {
            return _record;
        }
        finally
        {
            _gate.Release();
        }
    }

    public static CampaignHost Start(
        string campaignId,
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        GameDataRepository repository,
        CampaignStore? store = null)
    {
        if (options.Battles == HumanBattleMode.Tactical)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Tactical battles are not hosted before T325.");
        }

        var save = options.OpeningSavePath is { } path ? SaveManager.LoadFile(path, repository) : null;
        var seats = CampaignSeats.Resolve(options, save, repository);
        _ = new SeatAuthority(seats, seatTokens);
        var session = CampaignSessions.Open(options, repository, save);
        var record = new CampaignRecord(
            CampaignStore.FormatVersion,
            campaignId,
            DateTimeOffset.UtcNow,
            options.ScenarioId,
            session.State.ScenarioId,
            options.OpeningSavePath,
            options.Seed,
            options.Seats,
            options.Battles,
            EngineFingerprint.Current,
            seats.Values.Where(seat => seat.IsExternal)
                .ToDictionary(seat => seat.NationId, seat => TokenHash.Of(seatTokens[seat.NationId]), StringComparer.Ordinal));
        var host = new CampaignHost(campaignId, options, session, seats, seatTokens, store, record);
        host.OpeningLines = host.FlushOpening();
        if (store is not null)
        {
            store.WriteRecord(record);
            host.Remember(new JournalEntry(
                0, DateTimeOffset.UtcNow, "campaign_started", "host", null, null, null, true, null, null,
                session.State.Calendar.TurnIndex, host._stateHash, null, null));
        }

        return host;
    }

    public static CampaignHost Recover(CampaignStore store, GameDataRepository repository)
    {
        var id = store.CampaignId;
        var record = store.ReadRecord();
        if (record.FormatVersion != CampaignStore.FormatVersion)
        {
            throw new RecoveryException(
                id, $"journal format {record.FormatVersion} is not supported; this host reads format {CampaignStore.FormatVersion}.");
        }

        if (record.EngineHash != EngineFingerprint.Current)
        {
            throw new RecoveryException(id, "the campaign was written by another engine build; nothing was replayed.");
        }

        var read = store.ReadJournal();
        if (read.TruncatedAfterSeq is not null)
        {
            store.TrimJournal(read.LinesToKeep);
        }

        var started = read.Entries.FirstOrDefault(entry => entry.Kind == "campaign_started")
            ?? throw new RecoveryException(id, "the journal has no campaign start entry.");
        var options = new CampaignOptions(record.OptionsScenarioId, record.Seed, record.Seats, record.Battles, record.OpeningSavePath);
        var save = record.OpeningSavePath is { } openingPath ? SaveManager.LoadFile(openingPath, repository) : null;
        var seats = CampaignSeats.Resolve(options, save, repository);
        var from = 0;
        CampaignHost host;
        if (store.LatestCheckpoint() is { } checkpoint)
        {
            var at = read.Entries.LastOrDefault(entry => entry.Seq == checkpoint.Seq && entry.StateHash.Length > 0)
                ?? throw new RecoveryException(id, $"the checkpoint at seq {checkpoint.Seq} has no journal entry; the campaign was not opened.");
            var resolved = SaveManager.LoadFile(checkpoint.Path, repository);
            var session = new GameSession(resolved.World, resolved.Ruleset, resolved.Scenario, resolved.Save)
            {
                HumanBattles = record.Battles,
            };
            host = new CampaignHost(id, options, session, seats, record.TokenHashes, store, record);
            if (host._stateHash != at.StateHash)
            {
                throw new RecoveryException(
                    id, $"the checkpoint at seq {checkpoint.Seq} holds another state than its journal entry; the campaign was not opened.");
            }

            from = checkpoint.Seq;
        }
        else
        {
            var session = CampaignSessions.Open(options, repository, save);
            host = new CampaignHost(id, options, session, seats, record.TokenHashes, store, record);
            host.OpeningLines = host.FlushOpening();
            if (host._stateHash != started.StateHash)
            {
                throw new RecoveryException(id, "the opening does not replay to the recorded start state; the campaign was not opened.");
            }
        }

        host._lines.AddRange(read.Entries
            .Where(entry => entry.Seq <= from && entry.HasLine)
            .OrderBy(entry => entry.Seq)
            .Select(entry => entry.Line!));
        var trace = new List<(int Seq, string StateHash)>();
        foreach (var entry in read.Entries.Where(entry => entry.Seq > from && entry.HasLine).OrderBy(entry => entry.Seq))
        {
            host._session.Submit(entry.Line!);
            host._lines.Add(entry.Line!);
            host.Seq = entry.Seq;
            host._snapshot = host.Capture();
            host._stateHash = GameStateHash.Compute(host._session.State);
            if (host._stateHash != entry.StateHash)
            {
                throw new RecoveryException(
                    id, $"journal entry {entry.Seq} replays to another state; the campaign was not opened.");
            }

            trace.Add((entry.Seq, host._stateHash));
        }

        host._journal.AddRange(read.Entries);
        host.Seq = read.Entries.Count == 0 ? 0 : read.Entries.Max(entry => entry.Seq);
        host.RecoveredFromSeq = from;
        host.RecoveryTrace = trace;
        host.TruncatedAfterSeq = read.TruncatedAfterSeq;
        return host;
    }

    public async Task<OrderOutcome> SubmitOrderAsync(
        string nationId,
        string? verb,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Submit(nationId, verb, arguments, requestId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OrderOutcome> AutoPassAsync(
        string nationId,
        string? requestId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var refusal = Authority.RefuseAct(nationId, Snapshot);
            if (refusal is not null)
            {
                var refused = new OrderOutcome(false, "end", refusal.Code, refusal.Message, Array.Empty<string>(), Array.Empty<string>(), Seq, _stateHash, requestId);
                Remember(new JournalEntry(Seq, DateTimeOffset.UtcNow, "refused", nationId, requestId, "end", null, false, refusal.Code, refusal.Message,
                    Snapshot.State.Calendar.TurnIndex, _stateHash, null, null));
                return refused;
            }

            return SubmitLine(nationId, "end", "end", requestId, "auto_pass");
        }
        finally
        {
            _gate.Release();
        }
    }

    internal async Task<OrderOutcome> SubmitLineAsync(string nationId, string line, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var refusal = Authority.RefuseAct(nationId, Snapshot);
            if (refusal is not null)
            {
                return new OrderOutcome(false, null, refusal.Code, refusal.Message, Array.Empty<string>(), Array.Empty<string>(), Seq, _stateHash, null);
            }

            return SubmitLine(nationId, line.Split(' ')[0], line, null, "order");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> CheckpointAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    public string ExportReplay(string targetDirectory)
    {
        _gate.Wait();
        try
        {
            return CampaignStore.Export(targetDirectory, _record, _lines);
        }
        finally
        {
            _gate.Release();
        }
    }

    private IReadOnlyList<string> FlushOpening()
    {
        var output = _session.Submit(string.Empty);
        return Rendered(output).ToArray();
    }

    private OrderOutcome Submit(string nationId, string? verb, JsonObject? arguments, string? requestId)
    {
        if (requestId is not null && Executed(requestId, nationId) is { } again)
        {
            return again;
        }

        var refusal = Authority.RefuseAct(nationId, Snapshot);
        if (refusal is null)
        {
            refusal = OrderGateway.TryBuild(verb, arguments, out var line);
            if (refusal is null)
            {
                return SubmitLine(nationId, verb!, line, requestId, "order");
            }
        }

        Remember(new JournalEntry(
            Seq, DateTimeOffset.UtcNow, "refused", nationId, requestId, verb, null, false, refusal.Code, refusal.Message,
            Snapshot.State.Calendar.TurnIndex, _stateHash, null, null));
        return new OrderOutcome(
            false, verb, refusal.Code, refusal.Message, Array.Empty<string>(), Array.Empty<string>(), Seq, _stateHash, requestId);
    }

    private OrderOutcome? Executed(string requestId, string nationId)
    {
        var entry = _journal.LastOrDefault(candidate =>
            candidate.RequestId == requestId && candidate.Actor == nationId && candidate.Executed);
        if (entry is null)
        {
            return null;
        }

        var accepted = entry.Accepted == true;
        return new OrderOutcome(
            accepted,
            entry.Verb,
            accepted ? null : entry.Code,
            entry.Message,
            entry.Lines ?? Array.Empty<string>(),
            Array.Empty<string>(),
            entry.Seq,
            entry.StateHash,
            requestId);
    }

    private OrderOutcome SubmitLine(string nationId, string verb, string line, string? requestId, string kind)
    {
        var watchedIds = Authority.Seats.Values
            .Where(seat => seat.IsExternal)
            .ToDictionary(seat => seat.NationId, seat => SeatInvolvement.IdsOf(_session.State, seat.NationId), StringComparer.Ordinal);
        var ids = SeatInvolvement.IdsOf(_session.State, nationId);
        var newsBefore = _session.State.NewsLog.Slots.ToHashSet(ReferenceEqualityComparer.Instance);
        var output = _session.Submit(line);
        _lines.Add(line);
        Seq++;
        _snapshot = Capture();

        var typed = _session.LastOrderResult;
        bool accepted;
        string? code = null;
        string? message = null;
        var rendered = Rendered(output).ToArray();
        if (verb == "end")
        {
            accepted = true;
        }
        else if (typed is not null)
        {
            accepted = typed.IsAccepted;
            code = typed.Code?.Value;
            message = typed.Rejection?.Message;
        }
        else if (output.OpenBattleView is not null)
        {
            accepted = false;
            code = OrderCodes.BattleOpen;
            message = "The order opened a battle on the board.";
        }
        else
        {
            accepted = false;
            var first = rendered.FirstOrDefault(text => text.Length > 0) ?? "The engine refused the order.";
            code = first.StartsWith("Usage:", StringComparison.Ordinal) ? OrderCodes.InvalidArguments : OrderCodes.SessionRefused;
            message = first;
        }

        var outcome = new OrderOutcome(
            accepted,
            verb,
            accepted ? null : code,
            message,
            rendered,
            SeatInvolvement.Kinds(_lastEvents, ids),
            Seq,
            GameStateHash.Compute(_session.State),
            requestId);
        _stateHash = outcome.StateHash!;
        Remember(new JournalEntry(
            Seq, DateTimeOffset.UtcNow, kind, nationId, requestId, verb, line, accepted, outcome.Code, message,
            _session.State.Calendar.TurnIndex, _stateHash, rendered, null));
        var news = _session.State.NewsLog.Slots
            .Where(slot => !newsBefore.Contains(slot))
            .Select(slot => slot.Text)
            .ToArray();
        _eventLog.Add((Seq, _lastEvents, watchedIds, news));
        if (_eventLog.Count > EventLogCapacity)
        {
            _eventLog.RemoveAt(0);
        }

        if (accepted && verb == "end" && _store is not null)
        {
            Checkpoint();
        }

        return outcome;
    }

    private bool Checkpoint()
    {
        if (_store is null)
        {
            return false;
        }

        var turn = _session.State.Calendar.TurnIndex;
        if (_session.TryBuildSaveGame(out var save, out var refusal))
        {
            _store.WriteCheckpoint(Seq, save!);
            _store.DeleteCheckpointsExcept(Seq);
            Remember(new JournalEntry(
                Seq, DateTimeOffset.UtcNow, "checkpoint", "host", null, null, null, true, null, null, turn, _stateHash, null,
                _store.CheckpointName(Seq)));
            return true;
        }

        Remember(new JournalEntry(
            Seq, DateTimeOffset.UtcNow, "checkpoint_refused", "host", null, null, null, false, null, refusal, turn, _stateHash, null, null));
        return false;
    }

    private void Remember(JournalEntry entry)
    {
        _journal.Add(entry);
        _store?.AppendJournal(entry);
    }

    private CampaignSnapshot Capture()
    {
        var state = _session.State;
        var active = state.ActiveNationId;
        var seats = new Dictionary<string, SeatState>(StringComparer.Ordinal);
        var offers = new Dictionary<string, PendingPeaceOffer>(StringComparer.Ordinal);
        foreach (var (nationId, seat) in Authority.Seats)
        {
            var nation = state.NationById(nationId);
            seats[nationId] = new SeatState(
                nationId,
                seat.Kind,
                nation?.Control == SeatControl.Human,
                nation?.Eliminated ?? true,
                nationId == active);
            if (_session.PendingPeaceOfferFor(nationId) is { } offer)
            {
                offers[nationId] = offer;
            }
        }

        return new CampaignSnapshot(
            CampaignId,
            Seq,
            state,
            _session.World,
            _session.Ruleset,
            active,
            _session.IsGameOver,
            _session.OpenTacticalBattle,
            offers,
            state.PendingOffer,
            seats);
    }

    private static IEnumerable<string> Rendered(SessionOutput output) =>
        output.Lines.Where(line => line.Length > 0 && !line.StartsWith("> ", StringComparison.Ordinal));
}

internal static class CampaignSeats
{
    public static IReadOnlyDictionary<string, SeatAssignment> Resolve(CampaignOptions options, ResolvedSave? save, GameDataRepository repository)
    {
        if (save is not null)
        {
            if (save.Save.Battle is not null)
            {
                throw new ArgumentException("A save with an open battle cannot be opened before T325.", nameof(options));
            }

            var humans = save.Save.State.Nations
                .Where(nation => nation.Control == SeatControl.Human)
                .Select(nation => nation.Id)
                .ToHashSet(StringComparer.Ordinal);
            if (humans.Count == 0)
            {
                throw new ArgumentException("A save with no human seat cannot be opened as a campaign.", nameof(options));
            }

            if (options.ScenarioId is { } named && named != save.Save.ScenarioId)
            {
                throw new ArgumentException($"The save is scenario '{save.Save.ScenarioId}', not '{named}'.", nameof(options));
            }

            if (!humans.SetEquals(options.Seats.Keys))
            {
                throw new ArgumentException(
                    $"The save's human seats are [{string.Join(", ", humans.OrderBy(id => id, StringComparer.Ordinal))}]; kinds were given for [{string.Join(", ", options.Seats.Keys.OrderBy(id => id, StringComparer.Ordinal))}].",
                    nameof(options));
            }

            if (options.Seats.Any(pair => pair.Value == SeatKind.Computer))
            {
                throw new ArgumentException("Every human seat of the save needs an external seat.", nameof(options));
            }

            return options.Seats.ToDictionary(
                pair => pair.Key,
                pair => new SeatAssignment(pair.Key, pair.Value),
                StringComparer.Ordinal);
        }

        if (options.ScenarioId is not { } scenarioId)
        {
            throw new ArgumentException("A campaign needs a scenario or an opening save.", nameof(options));
        }

        var scenario = repository.Resolve(scenarioId).Scenario;
        var playable = scenario.Seats.Select(seat => seat.Nation).ToHashSet(StringComparer.Ordinal);
        var barbarians = scenario.Barbarians?.NationId;
        var external = 0;
        var seats = new Dictionary<string, SeatAssignment>(StringComparer.Ordinal);
        foreach (var (nationId, kind) in options.Seats)
        {
            if (nationId == barbarians)
            {
                if (kind != SeatKind.Computer)
                {
                    throw new ArgumentException("The barbarian faction is computer-controlled.", nameof(options));
                }

                continue;
            }

            if (!playable.Contains(nationId))
            {
                throw new ArgumentException($"Scenario '{scenarioId}' has no seat for nation '{nationId}'.", nameof(options));
            }

            if (kind != SeatKind.Computer)
            {
                external++;
            }

            seats[nationId] = new SeatAssignment(nationId, kind);
        }

        if (external == 0)
        {
            throw new ArgumentException("A campaign needs at least one external seat.", nameof(options));
        }

        foreach (var nationId in playable.Where(nationId => nationId != barbarians && !seats.ContainsKey(nationId)))
        {
            seats[nationId] = new SeatAssignment(nationId, SeatKind.Computer);
        }

        return seats;
    }
}

internal static class CampaignSessions
{
    public static GameSession Open(CampaignOptions options, GameDataRepository repository, ResolvedSave? save)
    {
        if (save is not null)
        {
            return new GameSession(save.World, save.Ruleset, save.Scenario, save.Save)
            {
                HumanBattles = options.Battles,
            };
        }

        return Build(repository.Resolve(options.ScenarioId!), options);
    }

    public static GameSession Build(ResolvedScenario campaign, CampaignOptions options)
    {
        var humans = options.Seats
            .Where(pair => pair.Value != SeatKind.Computer)
            .Select(pair => pair.Key)
            .ToArray();
        var scenario = campaign.Scenario with
        {
            Seats = ValueList.From(campaign.Scenario.Seats.Select(seat => humans.Contains(seat.Nation)
                ? seat with { Control = SeatControl.Human }
                : seat with { Control = SeatControl.Ai })),
        };

        return new GameSession(
            campaign.World,
            campaign.Ruleset,
            scenario,
            seedOverride: options.Seed,
            humanSeatNationId: humans.Length == 1 ? humans[0] : null)
        {
            HumanBattles = options.Battles,
        };
    }
}
