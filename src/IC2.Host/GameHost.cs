using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Engine.Serialization;
using IC2.Host.Abstractions;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orchestration;
using IC2.Host.Orders;
using IC2.Host.Persistence;

namespace IC2.Host;

public sealed class UnknownSeatTokenException : Exception
{
    public UnknownSeatTokenException()
        : base("The seat token is not known to this host.")
    {
    }
}

public sealed class UnknownCampaignException : Exception
{
    public UnknownCampaignException(string campaignId)
        : base($"Campaign '{campaignId}' is not open.")
    {
        CampaignId = campaignId;
    }

    public string CampaignId { get; }
}

public sealed class GameHost : ICampaignSeatApi, ICampaignAdminApi
{
    private readonly GameDataRepository _repository;
    private readonly string? _dataDirectory;
    private readonly IHostClock _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, CampaignHost> _campaigns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string CampaignId, string NationId)> _seatsByTokenHash = new(StringComparer.Ordinal);
    private readonly List<RecoveryIssue> _issues = new();
    private readonly List<string> _recovered = new();
    private readonly Dictionary<string, IReadOnlyList<(int Seq, string StateHash)>> _traces = new(StringComparer.Ordinal);
    private readonly List<RecoveryIssue> _clockFailures = new();

    public static GameHost Open(string gameDataDirectory, string? dataDirectory = null, IHostClock? clock = null) =>
        new(GameDataRepository.Load(gameDataDirectory), dataDirectory, clock);

    public static string FindGameData(string startDirectory)
    {
        for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "data");
            if (File.Exists(Path.Combine(candidate, "scenarios", "toy-3city.json")))
            {
                return candidate;
            }
        }

        throw new ArgumentException("The game data directory was not found above the executable; pass it explicitly.", nameof(startDirectory));
    }

    public GameHost(GameDataRepository repository)
        : this(repository, dataDirectory: null)
    {
    }

    public GameHost(GameDataRepository repository, string? dataDirectory, IHostClock? clock = null)
    {
        _repository = repository;
        _dataDirectory = dataDirectory;
        _clock = clock ?? new SystemHostClock();
        if (dataDirectory is not null)
        {
            Reopen();
        }
    }

    public IHostClock Clock => _clock;

    public IReadOnlyList<RecoveryIssue> RecoveryIssues => _issues.ToArray();

    public IReadOnlyList<string> RecoveredCampaignIds => _recovered.ToArray();

    public IReadOnlyList<RecoveryIssue> ClockFailures
    {
        get
        {
            lock (_clockFailures)
            {
                return _clockFailures.ToArray();
            }
        }
    }

    public IReadOnlyList<(int Seq, string StateHash)>? RecoveryTrace(string campaignId) =>
        _traces.TryGetValue(campaignId, out var trace) ? trace : null;

    public async Task<CampaignInfo> CreateCampaignAsync(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        CancellationToken cancellationToken)
    {
        var campaignId = CampaignIds.NewId();
        var hashes = TokenHashes(options, seatTokens).ToArray();
        if (hashes.Select(entry => entry.Hash).Distinct(StringComparer.Ordinal).Count() != hashes.Length)
        {
            throw new ArgumentException("Two seats share one token.", nameof(seatTokens));
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (hashes.Any(entry => _seatsByTokenHash.ContainsKey(entry.Hash)))
            {
                throw new ArgumentException("The token is already used by another seat.", nameof(seatTokens));
            }

            foreach (var (nationId, hash) in hashes)
            {
                _seatsByTokenHash.Add(hash, (campaignId, nationId));
            }
        }
        finally
        {
            _gate.Release();
        }

        CampaignStore? store = null;
        CampaignHost campaign;
        try
        {
            store = _dataDirectory is { } directory ? CampaignStore.Create(directory, campaignId) : null;
            campaign = CampaignHost.Start(campaignId, options, seatTokens, _repository, store, _clock);
        }
        catch
        {
            await DiscardAsync(store, campaignId).ConfigureAwait(false);
            throw;
        }

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                _campaigns.Add(campaign.CampaignId, campaign);
                return campaign.Info;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch
        {
            await DiscardAsync(store, campaignId).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<CreatedCampaign> CreateCampaignAsync(CreateCampaignRequest request, CancellationToken cancellationToken)
    {
        var options = CampaignRequests.ToOptions(request);
        var tokens = CampaignRequests.TokensFor(options.Seats.Where(pair => pair.Value != SeatKind.Computer).Select(pair => pair.Key));
        CampaignInfo info;
        try
        {
            info = await CreateCampaignAsync(options, tokens, cancellationToken).ConfigureAwait(false);
        }
        catch (IC2.Engine.Serialization.GameDataException ex)
        {
            throw new ArgumentException($"The game data does not hold what was asked for: {ex.Message}", ex);
        }

        return new CreatedCampaign(info, tokens);
    }

    public async Task<bool> CheckpointAsync(string campaignId, CancellationToken cancellationToken)
    {
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        return await campaign.CheckpointAsync(cancellationToken).ConfigureAwait(false);
    }

    public (string CampaignId, string NationId)? ResolveSeat(string seatToken)
    {
        var hash = TokenHash.Of(seatToken);
        return UnderGate(() => _seatsByTokenHash.TryGetValue(hash, out var seat) ? seat : ((string CampaignId, string NationId)?)null);
    }

    public bool DeleteCampaign(string campaignId)
    {
        CampaignHost? campaign;
        _gate.Wait();
        try
        {
            if (!_campaigns.Remove(campaignId, out campaign))
            {
                return false;
            }

            foreach (var hash in _seatsByTokenHash.Where(pair => pair.Value.CampaignId == campaignId).Select(pair => pair.Key).ToArray())
            {
                _seatsByTokenHash.Remove(hash);
            }

            _traces.Remove(campaignId);
            _recovered.Remove(campaignId);
        }
        finally
        {
            _gate.Release();
        }

        campaign!.Delete();
        return true;
    }

    public IReadOnlyList<CampaignInfo> ListCampaigns() => UnderGate(() =>
        _campaigns.Values.Select(campaign => campaign.Info).OrderBy(info => info.CampaignId, StringComparer.Ordinal).ToArray());

    public IReadOnlyList<ScenarioInfo> Scenarios() =>
        _repository.Scenarios.Select(scenario => new ScenarioInfo(
            scenario.Id,
            scenario.Name,
            scenario.Listed,
            scenario.Seats.Select(seat => seat.Nation).ToArray())).ToArray();

    public CampaignSnapshot? Snapshot(string campaignId) => UnderGate(() =>
        _campaigns.TryGetValue(campaignId, out var campaign) ? campaign.Snapshot : null);

    public MapView Terrain(string campaignId) =>
        TryGet(campaignId)?.Terrain() ?? throw new UnknownCampaignException(campaignId);

    public CampaignTurnView Turns(string campaignId) =>
        TryGet(campaignId)?.Turns() ?? throw new UnknownCampaignException(campaignId);

    public (int Version, IReadOnlyList<FeedEvent> Events) FeedIfChanged(string campaignId, int afterIndex, int knownVersion) =>
        TryGet(campaignId)?.FeedIfChanged(afterIndex, knownVersion) ?? throw new UnknownCampaignException(campaignId);
    public IReadOnlyList<FeedEvent> Feed(string campaignId, int afterIndex) =>
        TryGet(campaignId)?.Feed(afterIndex) ?? throw new UnknownCampaignException(campaignId);

    internal CampaignHost Campaign(string campaignId) =>
        TryGet(campaignId) ?? throw new UnknownCampaignException(campaignId);

    public CampaignStatusView Status(string seatToken) => WithSeat(seatToken, (campaign, nationId) => campaign.Status(nationId));

    public MapView Map(string seatToken, int x, int y, int width, int height) =>
        WithSeat(seatToken, (campaign, _) => campaign.Map(x, y, width, height));

    public IReadOnlyList<NationRow> Nations(string seatToken) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.Nations(nationId));

    public IReadOnlyList<ArmyRow> Armies(string seatToken, string? nationId) =>
        WithSeat(seatToken, (campaign, _) => campaign.Armies(nationId));

    public IReadOnlyList<FleetRow> Fleets(string seatToken, string? nationId) =>
        WithSeat(seatToken, (campaign, _) => campaign.Fleets(nationId));

    public IReadOnlyList<CityRow> Cities(string seatToken, string? nationId) =>
        WithSeat(seatToken, (campaign, _) => campaign.Cities(nationId));

    public NationView? Nation(string seatToken, string nationId) =>
        WithSeat(seatToken, (campaign, _) => campaign.Nation(nationId));

    public CityTable CityTable(string seatToken, CityQuery query) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.CityTable(nationId, query));

    public TurnDigestView? TurnDigest(string seatToken) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.TurnDigest(nationId));

    public SubmittedOrdersView SubmittedOrders(string seatToken, int? sinceSeq, string? requestId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.SubmittedOrders(nationId, sinceSeq, requestId));

    public OrderOutcome? ExecutedOrder(string seatToken, string requestId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.ExecutedOrder(nationId, requestId));

    public CityView? City(string seatToken, string cityId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.City(cityId, nationId));

    public ForceView? Force(string seatToken, string unitId) =>
        WithSeat(seatToken, (campaign, _) => campaign.Force(unitId));

    public EventsView Events(string seatToken, int sinceSeq, bool includeNews = true) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.Events(nationId, sinceSeq, includeNews));

    public PlanResult<MovesView> Moves(string seatToken, string unitId, bool compact = false) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.Moves(nationId, unitId, compact));

    public PlanResult<AttackOptionsView> CheckAttack(string seatToken, string attackerId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.CheckAttack(nationId, attackerId));

    public PlanResult<CityOrdersView> CityOrders(string seatToken, string cityId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.CityOrders(nationId, cityId));

    public PlanResult<TaxPreviewView> TaxPreview(string seatToken, int rate) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.TaxPreview(nationId, rate));

    public RulesView Rules(string seatToken, string? topic) =>
        WithSeat(seatToken, (campaign, _) => campaign.Rules(topic));

    public async Task<OrderOutcome> SubmitOrderAsync(
        string seatToken,
        string? verb,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken)
    {
        var (campaignId, nationId) = await FindSeatAsync(seatToken, cancellationToken).ConfigureAwait(false);
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        return await campaign.SubmitOrderAsync(nationId, verb, arguments, requestId, cancellationToken).ConfigureAwait(false);
    }

    public BattleView Battle(string seatToken) => WithSeat(seatToken, (campaign, _) => campaign.Battle());

    public BattleView BattleOf(string campaignId) =>
        TryGet(campaignId)?.Battle() ?? throw new UnknownCampaignException(campaignId);

    public async Task<OrderOutcome> SubmitBattleOrderAsync(
        string seatToken,
        string? action,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken)
    {
        var (campaignId, nationId) = await FindSeatAsync(seatToken, cancellationToken).ConfigureAwait(false);
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        return await campaign.SubmitBattleOrderAsync(nationId, action, arguments, requestId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OrderOutcome> SwitchBattleGeneralAsync(string campaignId, string nationId, CancellationToken cancellationToken)
    {
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        return await campaign.SwitchBattleGeneralAsync(nationId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OrderOutcome> AutoPassAsync(
        string seatToken,
        string? requestId,
        CancellationToken cancellationToken)
    {
        var (campaignId, nationId) = await FindSeatAsync(seatToken, cancellationToken).ConfigureAwait(false);
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        return await campaign.AutoPassAsync(nationId, requestId, cancellationToken).ConfigureAwait(false);
    }

    public async Task PauseAsync(string campaignId, CancellationToken cancellationToken)
    {
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        await campaign.PauseAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ResumeAsync(string campaignId, CancellationToken cancellationToken)
    {
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        await campaign.ResumeAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HandOverSeatAsync(
        string campaignId,
        string nationId,
        SeatKind kind,
        string newToken,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newToken);
        var hash = TokenHash.Of(newToken);
        var staleHashes = new List<string>();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        CampaignHost campaign;
        try
        {
            campaign = _campaigns.TryGetValue(campaignId, out var found)
                ? found
                : throw new UnknownCampaignException(campaignId);
            campaign.CheckHandOver(nationId, kind);
            var clash = _seatsByTokenHash.TryGetValue(hash, out var taken)
                && !(taken.CampaignId == campaignId && taken.NationId == nationId);
            if (clash)
            {
                throw new ArgumentException("The token is already used by another seat.", nameof(newToken));
            }

            staleHashes.AddRange(_seatsByTokenHash
                .Where(pair => pair.Value.CampaignId == campaignId && pair.Value.NationId == nationId)
                .Select(pair => pair.Key));
            foreach (var stale in staleHashes)
            {
                _seatsByTokenHash.Remove(stale);
            }

            _seatsByTokenHash[hash] = (campaignId, nationId);
        }
        catch
        {
            foreach (var stale in staleHashes)
            {
                _seatsByTokenHash.TryAdd(stale, (campaignId, nationId));
            }

            throw;
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            await campaign.HandOverSeatAsync(nationId, kind, newToken, CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (_seatsByTokenHash.TryGetValue(hash, out var mine) && mine.CampaignId == campaignId && mine.NationId == nationId)
                {
                    _seatsByTokenHash.Remove(hash);
                }

                foreach (var stale in staleHashes)
                {
                    _seatsByTokenHash.TryAdd(stale, (campaignId, nationId));
                }
            }
            finally
            {
                _gate.Release();
            }

            throw;
        }
    }

    public async Task<int> ExpireTurnsAsync(CancellationToken cancellationToken = default)
    {
        CampaignHost[] campaigns;
        _gate.Wait();
        try
        {
            campaigns = _campaigns.Values.ToArray();
        }
        finally
        {
            _gate.Release();
        }

        var expired = 0;
        foreach (var campaign in campaigns)
        {
            try
            {
                if (await campaign.ExpireTurnAsync(cancellationToken).ConfigureAwait(false))
                {
                    expired++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                RecordClockFailure(campaign.CampaignId, ex.Message);
            }
        }

        return expired;
    }

    private void RecordClockFailure(string campaignId, string message)
    {
        lock (_clockFailures)
        {
            _clockFailures.Add(new RecoveryIssue(campaignId, $"the turn clock could not run: {message}"));
            if (_clockFailures.Count > 50)
            {
                _clockFailures.RemoveAt(0);
            }
        }
    }

    public IDisposable StartTurnClock(TimeSpan period) => new TurnClockLoop(this, period);

    private static IEnumerable<(string NationId, string Hash)> TokenHashes(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens) =>
        options.Seats
            .Where(pair => pair.Value != SeatKind.Computer)
            .Select(pair => (pair.Key, seatTokens.TryGetValue(pair.Key, out var token)
                ? TokenHash.Of(token)
                : throw new ArgumentException($"Seat '{pair.Key}' has no token.", nameof(seatTokens))));

    private T UnderGate<T>(Func<T> work)
    {
        _gate.Wait();
        try
        {
            return work();
        }
        finally
        {
            _gate.Release();
        }
    }

    private CampaignHost? TryGet(string campaignId) => UnderGate(() =>
        _campaigns.TryGetValue(campaignId, out var campaign) ? campaign : null);

    private async Task DiscardAsync(CampaignStore? store, string campaignId)
    {
        try
        {
            store?.Delete();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var hash in _seatsByTokenHash.Where(pair => pair.Value.CampaignId == campaignId).Select(pair => pair.Key).ToArray())
            {
                _seatsByTokenHash.Remove(hash);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Reopen()
    {
        foreach (var store in CampaignStore.OpenAll(_dataDirectory!))
        {
            try
            {
                var campaign = CampaignHost.Recover(store, _repository, _clock);
                foreach (var (nationId, hash) in campaign.Record().TokenHashes)
                {
                    _seatsByTokenHash[hash] = (campaign.CampaignId, nationId);
                }

                _campaigns.Add(campaign.CampaignId, campaign);
                _traces[campaign.CampaignId] = campaign.RecoveryTrace;
                _recovered.Add(campaign.CampaignId);
                if (campaign.TruncatedAfterSeq is { } after)
                {
                    _issues.Add(new RecoveryIssue(
                        campaign.CampaignId, $"the last journal line was truncated after seq {after}; it was dropped."));
                }

                if (campaign.UnusableCheckpoint is { } unusable)
                {
                    _issues.Add(new RecoveryIssue(campaign.CampaignId, unusable));
                }
            }
            catch (RecoveryException ex)
            {
                _issues.Add(new RecoveryIssue(ex.CampaignId, ex.Message));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _issues.Add(new RecoveryIssue(store.CampaignId, ex.Message));
            }
        }
    }

    private T WithSeat<T>(string seatToken, Func<CampaignHost, string, T> call)
    {
        CampaignHost campaign;
        string nationId;
        _gate.Wait();
        try
        {
            if (!_seatsByTokenHash.TryGetValue(TokenHash.Of(seatToken), out var seat))
            {
                throw new UnknownSeatTokenException();
            }

            nationId = seat.NationId;
            campaign = _campaigns.TryGetValue(seat.CampaignId, out var found)
                ? found
                : throw new UnknownCampaignException(seat.CampaignId);
        }
        finally
        {
            _gate.Release();
        }

        return call(campaign, nationId);
    }

    private async Task<(string CampaignId, string NationId)> FindSeatAsync(string seatToken, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return _seatsByTokenHash.TryGetValue(TokenHash.Of(seatToken), out var seat)
                ? seat
                : throw new UnknownSeatTokenException();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<CampaignHost> FindCampaignAsync(string campaignId, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return _campaigns.TryGetValue(campaignId, out var campaign)
                ? campaign
                : throw new UnknownCampaignException(campaignId);
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed class TurnClockLoop : IDisposable
    {
        private readonly GameHost _host;
        private readonly TimeSpan _period;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        public TurnClockLoop(GameHost host, TimeSpan period)
        {
            _host = host;
            _period = period;
            _loop = Task.Run(RunAsync);
        }

        private async Task RunAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_period, _stop.Token).ConfigureAwait(false);
                    await _host.ExpireTurnsAsync(_stop.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _ = _loop.ContinueWith(
                _ => _stop.Dispose(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }
}
