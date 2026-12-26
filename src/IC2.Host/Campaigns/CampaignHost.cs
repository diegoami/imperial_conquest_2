using IC2.Host.Orchestration;
using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host.Authority;
using IC2.Host.Events;
using IC2.Host.Orders;
using IC2.Host.Observation;
using IC2.Host.Persistence;

namespace IC2.Host.Campaigns;

public sealed class CampaignBrokenException(string campaignId, string message) : Exception(message)
{
    public string CampaignId { get; } = campaignId;
}

public sealed partial class CampaignHost
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<string> _lines = new();
    private readonly List<JournalEntry> _journal = new();
    private readonly List<(int Seq, IReadOnlyList<DomainEvent> Events, IReadOnlyDictionary<string, IReadOnlySet<string>> Watched, IReadOnlyList<string> News)>
        _eventLog = new();
    private readonly GameSession _session;

    internal Func<string, int, bool>? BattlePeaceDecision
    {
        set => _session.BattlePeaceDecision = value;
    }

    private readonly CampaignStore? _store;
    private CampaignRecord _record;
    private IReadOnlyList<DomainEvent> _lastEvents = Array.Empty<DomainEvent>();
    private volatile CampaignSnapshot _snapshot;
    private string _stateHash;
    private string? _broken;
    private bool _paused;
    private int _journalVersion;
    private SeatDigests _digests = new();
    private int _eventsHeldAfterSeq;

    private CampaignHost(
        CampaignOptions options,
        GameSession session,
        SeatAuthority authority,
        CampaignStore? store,
        CampaignRecord record,
        IHostClock clock)
    {
        Options = options;
        CampaignId = record.CampaignId;
        _session = session;
        _store = store;
        _record = record;
        Authority = authority;
        Clock = clock;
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

    internal IReadOnlyList<ObserverBattleReplay> LastAutomaticFieldBattles => _session.LastObserverBattles;

    public string StateHash => _stateHash;

    public string? BrokenReason => Volatile.Read(ref _broken);

    public IHostClock Clock { get; }

    public CampaignTurnLimits TurnLimits => new(Options.LlmTurnTimeoutSeconds, Options.HumanTurnTimeoutSeconds);

    public int? RecoveredFromSeq { get; private set; }

    public int? TruncatedAfterSeq { get; private set; }

    public string? UnusableCheckpoint { get; private set; }

    public IReadOnlyList<(int Seq, string StateHash)> RecoveryTrace { get; private set; } = Array.Empty<(int Seq, string StateHash)>();

    public int JournalVersion => Volatile.Read(ref _journalVersion);

    public bool IsDeleted { get; private set; }

    public IReadOnlyList<JournalEntry> Journal
    {
        get
        {
            _gate.Wait();
            try
            {
                return _journal.ToArray();
            }
            finally
            {
                _gate.Release();
            }
        }
    }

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
        CampaignStore? store = null,
        IHostClock? clock = null)
    {
        var now = clock?.UtcNow ?? DateTimeOffset.UtcNow;
        CampaignTurnLimits.Validate(options.LlmTurnTimeoutSeconds, nameof(options.LlmTurnTimeoutSeconds));
        CampaignTurnLimits.Validate(options.HumanTurnTimeoutSeconds, nameof(options.HumanTurnTimeoutSeconds));
        var save = options.OpeningSavePath is { } path ? SaveManager.LoadFile(path, repository) : null;
        var seats = CampaignSeats.Resolve(options, save, repository);
        var authority = new SeatAuthority(seats, seatTokens);
        var session = CampaignSessions.Open(options, repository, save);
        var record = new CampaignRecord(
            CampaignStore.FormatVersion,
            campaignId,
            now,
            options.ScenarioId,
            session.State.ScenarioId,
            options.OpeningSavePath,
            options.Seed,
            options.Seats,
            options.Battles,
            EngineFingerprint.Current,
            authority.Seats.Values.Where(seat => seat.IsExternal)
                .ToDictionary(seat => seat.NationId, seat => authority.TokenHashes[seat.NationId], StringComparer.Ordinal),
            options.LlmTurnTimeoutSeconds,
            options.HumanTurnTimeoutSeconds, options.ComputerBattles, options.RepeatInterruptedTurn, options.LegacyMapPeace);
        var host = new CampaignHost(options, session, authority, store, record, clock ?? new SystemHostClock());
        host.OpeningLines = host.FlushOpening();
        host.WatchFromOpening();
        if (store is not null)
        {
            store.WriteRecord(record);
        }

        host.Remember(new JournalEntry(
            0, now, "campaign_started", "host", null, null, null, true, null, null,
            session.State.Calendar.TurnIndex, host._stateHash, null, null));
        return host;
    }

    public static CampaignHost Recover(CampaignStore store, GameDataRepository repository, IHostClock? clock = null)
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
        CampaignTurnLimits.Validate(record.LlmTurnTimeoutSeconds, nameof(record.LlmTurnTimeoutSeconds));
        CampaignTurnLimits.Validate(record.HumanTurnTimeoutSeconds, nameof(record.HumanTurnTimeoutSeconds));


        var read = store.ReadJournal();
        if (read.TruncatedAfterSeq is not null)
        {
            store.TrimJournal(read.LinesToKeep);
        }

        var started = read.Entries.FirstOrDefault(entry => entry.Kind == "campaign_started")
            ?? throw new RecoveryException(id, "the journal has no campaign start entry.");
        var options = new CampaignOptions(record.OptionsScenarioId, record.Seed, record.Seats, record.Battles, record.OpeningSavePath, record.LlmTurnTimeoutSeconds, record.HumanTurnTimeoutSeconds,
            record.ComputerBattles, record.RepeatInterruptedTurn, record.LegacyMapPeace);
        var opening = new Lazy<ResolvedSave?>(() =>
            record.OpeningSavePath is { } openingPath ? SaveManager.LoadFile(openingPath, repository) : null);
        var seats = CampaignSeats.Resolve(options, opening.Value, repository);
        var host = OpenFromZero(store, repository, record, options, seats, opening.Value, started, clock ?? new SystemHostClock());
        var from = 0;
        if (store.LatestCheckpoint() is { } checkpoint)
        {
            if (OpenFromCheckpoint(store, repository, record, options, seats, checkpoint, read, out var problem, clock ?? new SystemHostClock()) is { } fromCheckpoint)
            {
                host = fromCheckpoint;
                from = checkpoint.Seq;
            }
            else
            {
                store.DiscardCheckpoint(checkpoint);
                host.UnusableCheckpoint =
                    $"the checkpoint at seq {checkpoint.Seq} could not be used ({problem}); the campaign was replayed from the opening.";
            }
        }

        host.Replay(read, from);
        return host;
    }

    private static CampaignHost OpenFromZero(
        CampaignStore store,
        GameDataRepository repository,
        CampaignRecord record,
        CampaignOptions options,
        IReadOnlyDictionary<string, SeatAssignment> seats,
        ResolvedSave? opening,
        JournalEntry started,
        IHostClock clock)
    {
        var session = CampaignSessions.Open(options, repository, opening);
            var host = new CampaignHost(options, session, SeatAuthority.FromHashes(seats, record.TokenHashes), store, record, clock);
        host.OpeningLines = host.FlushOpening();
        host.WatchFromOpening();
        if (host._stateHash != started.StateHash)
        {
            throw new RecoveryException(
                record.CampaignId, "the opening does not replay to the recorded start state; the campaign was not opened.");
        }

        return host;
    }

    private static CampaignHost? OpenFromCheckpoint(
        CampaignStore store,
        GameDataRepository repository,
        CampaignRecord record,
        CampaignOptions options,
        IReadOnlyDictionary<string, SeatAssignment> seats,
        Checkpoint checkpoint,
        JournalRead read,
        out string? problem,
        IHostClock clock)
    {
        problem = null;
        var at = read.Entries.LastOrDefault(entry => entry.Seq == checkpoint.Seq);
        if (at is null)
        {
            problem = "no journal entry holds its state";
            return null;
        }

        try
        {
            var resolved = SaveManager.LoadFile(checkpoint.Path, repository);
            var session = new GameSession(resolved.World, resolved.Ruleset, resolved.Scenario, resolved.Save)
            {
                HumanBattles = record.Battles,
                ComputerBattles = record.ComputerBattles ?? (record.Battles == HumanBattleMode.ComputerGenerals ? ComputerBattleMode.Map : ComputerBattleMode.Formula),
                RepeatInterruptedTurn = record.RepeatInterruptedTurn,
                LegacyMapPeace = record.LegacyMapPeace,
            };
            var host = new CampaignHost(options, session, SeatAuthority.FromHashes(seats, record.TokenHashes), store, record, clock);
            if (host._stateHash != at.StateHash)
            {
                problem = $"it holds another state than journal entry {at.Seq}$";
                return null;
            }

            host.OpenFromCheckpointLines(read, checkpoint.Seq);
            host._digests = SeatDigests.Load(store, checkpoint.Seq);
            host._eventsHeldAfterSeq = checkpoint.Seq;
            return host;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problem = ex.Message;
            return null;
        }
    }

    private void OpenFromCheckpointLines(JournalRead read, int seq)
    {
        _gate.Wait();
        try
        {
            _lines.AddRange(read.Entries
                .Where(entry => entry.Seq <= seq && entry.HasLine)
                .OrderBy(entry => entry.Seq)
                .Select(entry => entry.Line!));
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Replay(JournalRead read, int from)
    {
        var trace = new List<(int Seq, string StateHash)>();
        Seq = from;
        foreach (var entry in read.Entries.Where(entry => entry.Seq > from && entry.HasLine).OrderBy(entry => entry.Seq))
        {
            var watch = BeforeLine(entry.Actor, entry.Line!);
            _session.Submit(entry.Line!);
            _lines.Add(entry.Line!);
            Seq = entry.Seq;
            AfterLine(watch);
            _stateHash = GameStateHash.Compute(_session.State);
            if (_stateHash != entry.StateHash)
            {
                throw new RecoveryException(
                    CampaignId, $"journal entry {entry.Seq} replays to another state; the campaign was not opened.");
            }

            trace.Add((entry.Seq, _stateHash));
        }

        _journal.AddRange(read.Entries.Select((entry, index) => entry with { Index = index + 1 }));
        Volatile.Write(ref _journalVersion, _journalVersion + 1);
        Seq = read.Entries.Count == 0 ? 0 : read.Entries.Max(entry => entry.Seq);
        _paused = TurnClock.IsPaused(read.Entries);
        _stateHash = GameStateHash.Compute(_session.State);
        _snapshot = Capture();
        MarkCities(Seq);
        RecoveredFromSeq = from;
        RecoveryTrace = trace;
        TruncatedAfterSeq = read.TruncatedAfterSeq;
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
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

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
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            if (requestId is not null && requestId.StartsWith(AutoPassPrefix, StringComparison.Ordinal))
            {
                return Refused(nationId, "end", requestId, InvalidRequestId());
            }

            var key = RequestKey(requestId);
            if (key is not null && Executed(key, nationId) is { } again)
            {
                return again;
            }

            if (Authority.RefuseAct(nationId, Snapshot) is { } refusal)
            {
                return Refused(nationId, "end", key, refusal);
            }

            if (OrderGateway.TryBuild("end", null, out var line) is { } notBuilt)
            {
                return Refused(nationId, "end", key, notBuilt);
            }

            return SubmitLine(nationId, "end", line, key, "auto_pass");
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
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            var verb = line.Split(' ')[0];
            return Authority.RefuseAct(nationId, Snapshot) is { } refusal
                ? Refused(nationId, verb, null, refusal)
                : SubmitLine(nationId, verb, line, null, "order");
        }
        finally
        {
            _gate.Release();
        }
    }

    public BattleView Battle() => BattleViews.Of(Snapshot);

    public async Task<OrderOutcome> SubmitBattleOrderAsync(
        string nationId,
        string? action,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            if (requestId is not null && requestId.StartsWith(AutoPassPrefix, StringComparison.Ordinal))
            {
                return Refused(nationId, "battle", requestId, InvalidRequestId());
            }

            var key = RequestKey(requestId);
            if (key is not null && Executed(key, nationId) is { } again)
            {
                return again;
            }

            var refusal = Authority.RefuseBattleOrder(nationId, Snapshot);
            string? line = null;
            if (refusal is null)
            {
                refusal = BattleGateway.TryBuild(action, arguments, out line);
            }

            return refusal is { } refused ? Refused(nationId, "battle", key, refused) : SubmitBattleLine(nationId, line!, key, "order");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OrderOutcome> SwitchBattleGeneralAsync(string nationId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            if (Snapshot.OpenBattle is not { } battle)
            {
                return Refused(nationId, "battle", null, new OrderRefusal(OrderCodes.BattleClosed, "No battle is open."));
            }

            if (SeatAuthority.SideOf(battle, nationId) is not { } side)
            {
                return Refused(nationId, "battle", null, new OrderRefusal(OrderCodes.NotYourBattleMove, $"'{nationId}' is not fighting this battle."));
            }

            if (battle.ComputerControlled[side])
            {
                return Refused(nationId, "battle", null, new OrderRefusal(OrderCodes.NotYourSeat, $"'{nationId}' is played by the computer."));
            }

            if (battle.SideToMove != side)
            {
                return Refused(
                    nationId, "battle", null,
                    new OrderRefusal(OrderCodes.NotYourBattleMove, $"The Computer general can be switched on only for the side to move, {ToMove(battle)}."));
            }

            if (battle.ComputerGeneral[side])
            {
                return Refused(nationId, "battle", null, new OrderRefusal(OrderCodes.InvalidArguments, $"The Computer general is already on for {nationId}."));
            }

            return SubmitBattleLine(nationId, "battle general on", null, "system_order");
        }
        finally
        {
            _gate.Release();
        }
    }

    private OrderOutcome SubmitBattleLine(string nationId, string line, string? requestId, string kind)
    {
        var watch = BeforeLine(nationId, line);
        var ids = SeatInvolvement.IdsOf(_session.State, nationId);
        var before = _session.OpenTacticalBattle;
        var output = _session.Submit(line);
        _lines.Add(line);
        Seq++;
        _snapshot = Capture();

        var typed = _session.LastBattleOrderResult;
        var rendered = Rendered(output).ToArray();
        var battle = _session.OpenTacticalBattle;
        bool accepted;
        string? message = null;
        if (typed is not null)
        {
            accepted = typed.Accepted;
            message = accepted ? null : typed.Lines.FirstOrDefault() ?? "The engine refused the battle order.";
        }
        else
        {
            message = rendered.FirstOrDefault(text => text.StartsWith("Usage:", StringComparison.Ordinal));
            accepted = message is null;
        }

        var reportAt = Array.FindIndex(rendered, text => text.StartsWith("Battle ended.", StringComparison.Ordinal));
        var report = reportAt >= 0 ? rendered.Skip(reportAt).ToArray() : null;
        var outcome = new OrderOutcome(
            accepted,
            "battle",
            accepted ? null : OrderCodes.InvalidArguments,
            message,
            rendered,
            SeatInvolvement.Kinds(_lastEvents, ids),
            Seq,
            GameStateHash.Compute(_session.State),
            requestId);
        _stateHash = outcome.StateHash!;
        var halfRoundStarted = battle is not null && (before is null || before.Counter != battle.Counter);
        Remember(Entry(
            kind, nationId, requestId, "battle", line, accepted, OrderCodes.InvalidArguments, message, rendered, null,
            (before is null) != (battle is null) ? battle is not null : null,
            battle is null ? null : ToMove(battle),
            report));
        AfterLine(watch);

        if (_store is not null && (halfRoundStarted || report is not null))
        {
            Checkpoint();
        }

        return outcome;
    }

    public async Task<bool> CheckpointAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_broken is { } broken)
            {
                throw new CampaignBrokenException(CampaignId, broken);
            }

            return Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    internal void Delete() => _store?.Delete();

    public (int Version, IReadOnlyList<FeedEvent> Events) FeedIfChanged(int afterIndex, int knownVersion)
    {
        var version = JournalVersion;
        return version == knownVersion ? (version, Array.Empty<FeedEvent>()) : (version, Feed(afterIndex));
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

    private static string? RequestKey(string? requestId) =>
        string.IsNullOrWhiteSpace(requestId) ? null : requestId;

    private OrderOutcome Submit(string nationId, string? verb, JsonObject? arguments, string? requestId)
    {
        if (requestId is not null && requestId.StartsWith(AutoPassPrefix, StringComparison.Ordinal))
        {
            return Refused(nationId, verb, requestId, InvalidRequestId());
        }
        var key = RequestKey(requestId);
        if (key is not null && Executed(key, nationId) is { } again)
        {
            return again;
        }

        var refusal = Authority.RefuseAct(nationId, Snapshot);
        if (refusal is null)
        {
            refusal = OrderGateway.TryBuild(verb, arguments, out var line);
            if (refusal is null)
            {
                return SubmitLine(nationId, verb!, line, key, "order");
            }
        }

        return Refused(nationId, verb, key, refusal);
    }

    private static OrderRefusal InvalidRequestId() =>
        new(OrderCodes.InvalidArguments, "'request_id' may not start with '" + AutoPassPrefix + "'.");

    private OrderOutcome Refused(string nationId, string? verb, string? requestId, OrderRefusal refusal)
    {
        Remember(new JournalEntry(
            Seq, Clock.UtcNow, "refused", nationId, requestId, verb, null, false, refusal.Code, refusal.Message,
            Snapshot.State.Calendar.TurnIndex, _stateHash, null, null));
        return new OrderOutcome(
            false, verb, refusal.Code, refusal.Message, Array.Empty<string>(), Array.Empty<string>(), Seq, _stateHash, requestId);
    }

    private OrderOutcome? Executed(string requestId, string nationId, string? kind = null) =>
        _journal.LastOrDefault(candidate =>
                candidate.RequestId == requestId && candidate.Actor == nationId && candidate.Executed
                && (kind is null || candidate.Kind == kind))
            is { } entry
            ? OutcomeOf(entry, requestId)
            : null;

    private static OrderOutcome OutcomeOf(JournalEntry entry, string requestId)
    {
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
        var watch = BeforeLine(nationId, line);
        var ids = SeatInvolvement.IdsOf(_session.State, nationId);
        var battleBefore = _session.OpenTacticalBattle;
        var output = _session.Submit(line);
        _lines.Add(line);
        Seq++;
        _snapshot = Capture();

        var typed = _session.LastOrderResult;
        var opened = battleBefore is null && _session.OpenTacticalBattle is not null;
        bool accepted;
        string? code = null;
        string? message = null;
        var rendered = Rendered(output).ToArray();
        if (verb == "end")
        {
            accepted = true;
        }
        else if (opened)
        {
            accepted = true;
            message = "The attack opened a battle on the board.";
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
            message = "A battle is open, so the engine refused the order.";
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
        Remember(Entry(
            kind, nationId, requestId, verb, line, accepted, outcome.Code, message, rendered,
            verb == "end" ? ComputerSeatsPlayed(nationId) : null,
            opened ? true : null,
            opened && _session.OpenTacticalBattle is { } battle ? ToMove(battle) : null,
            null));
        AfterLine(watch);

        if (_store is not null && ((accepted && verb == "end") || opened))
        {
            Checkpoint();
        }

        return outcome;
    }

    private JournalEntry Entry(
        string kind,
        string nationId,
        string? requestId,
        string? verb,
        string line,
        bool accepted,
        string? code,
        string? message,
        IReadOnlyList<string> rendered,
        IReadOnlyList<string>? computerSeats,
        bool? battleOpen,
        string? battleToMove,
        IReadOnlyList<string>? battleReport) =>
        new(
            Seq, Clock.UtcNow, kind, nationId, requestId, verb, line, accepted, accepted ? null : code, message,
            _session.State.Calendar.TurnIndex, _stateHash, rendered, null, null, null, null, computerSeats, 0,
            battleOpen, battleToMove, battleReport);

    private static string ToMove(TacticalBattleView battle) => SeatAuthority.NationOf(battle, battle.SideToMove);

    private bool Checkpoint()
    {
        if (_store is null)
        {
            return false;
        }

        var turn = _session.State.Calendar.TurnIndex;
        if (!_session.TryBuildSaveGame(out var save, out var refusal))
        {
            Remember(new JournalEntry(
                Seq, Clock.UtcNow, "checkpoint_refused", "host", null, null, null, false, null, refusal, turn, _stateHash, null,
                null));
            return false;
        }

        _digests.Save(_store, Seq);
        string? file;
        try
        {
            _store.WriteCheckpoint(Seq, save!);
            file = _store.CheckpointName(Seq);
        }
        catch (Exception ex) when (ex is SaveWriteException or IOException or UnauthorizedAccessException)
        {
            file = null;
            refusal = "the checkpoint could not be written";
        }

        if (file is null)
        {
            Remember(new JournalEntry(
                Seq, Clock.UtcNow, "checkpoint_refused", "host", null, null, null, false, null, refusal, turn, _stateHash, null,
                null));
            return false;
        }

        try
        {
            _store.DeleteCheckpointsExcept(Seq);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        Remember(new JournalEntry(
            Seq, Clock.UtcNow, "checkpoint", "host", null, null, null, true, null, null, turn, _stateHash, null, file));
        return true;
    }

    private void Remember(JournalEntry entry)
    {
        entry = Enrich(entry) with { Index = _journal.Count + 1 };
        if (_store is not null)
        {
            try
            {
                _store.AppendJournal(entry);
            }
            catch (IOException)
            {
                Volatile.Write(ref _broken, "the journal could not be written");
                throw new CampaignBrokenException(CampaignId, "the journal could not be written");
            }
            catch (UnauthorizedAccessException)
            {
                Volatile.Write(ref _broken, "the journal could not be written");
                throw new CampaignBrokenException(CampaignId, "the journal could not be written");
            }
        }

        Volatile.Write(ref _journalVersion, _journalVersion + 1);
        _journal.Add(entry);
    }

    private JournalEntry Enrich(JournalEntry entry) => entry with
    {
        ActiveNationId = entry.ActiveNationId ?? _session.State.ActiveNationId,
        FallenSeats = entry.FallenSeats ?? FallenSeats(),
        GameOver = entry.GameOver ?? _session.IsGameOver,
    };

    private string[] FallenSeats() => Authority.Seats.Values
        .Where(seat => seat.IsExternal && Snapshot.Seats.TryGetValue(seat.NationId, out var state) && state.HasFallen)
        .Select(seat => seat.NationId)
        .ToArray();

    private string[] ComputerSeatsPlayed(string actor)
    {
        var order = _session.State.TurnOrder;
        var start = -1;
        for (var index = 0; index < order.Count; index++)
        {
            if (order[index] == actor)
            {
                start = index;
            }
        }

        var active = _session.State.ActiveNationId;
        var played = new List<string>();
        if (start < 0 || order.Count == 0)
        {
            return played.ToArray();
        }

        for (var step = 1; step <= order.Count; step++)
        {
            var nationId = order[(start + step) % order.Count];
            if (nationId == active)
            {
                break;
            }

            if (Authority.Seats.TryGetValue(nationId, out var seat) && !seat.IsExternal)
            {
                played.Add(nationId);
            }
        }

        return played.ToArray();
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
            seats,
            _paused,
            _session.HumanBattles == HumanBattleMode.Tactical);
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
                throw new ArgumentException("A campaign cannot start from a save with an open battle.", nameof(options));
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
                ComputerBattles = options.ComputerBattles ?? (options.Battles == HumanBattleMode.ComputerGenerals ? ComputerBattleMode.Map : ComputerBattleMode.Formula),
                RepeatInterruptedTurn = options.RepeatInterruptedTurn,
                LegacyMapPeace = options.LegacyMapPeace,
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
            humanSeatNationId: humans.Length == 1 ? humans[0] : null,
            humanBattles: options.Battles)
        {
            ComputerBattles = options.ComputerBattles ?? (options.Battles == HumanBattleMode.ComputerGenerals ? ComputerBattleMode.Map : ComputerBattleMode.Formula),
            RepeatInterruptedTurn = options.RepeatInterruptedTurn,
            LegacyMapPeace = options.LegacyMapPeace,
        };
    }
}
