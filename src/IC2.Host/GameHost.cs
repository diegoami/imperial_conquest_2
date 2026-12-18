using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Engine.Serialization;
using IC2.Host.Abstractions;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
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
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, CampaignHost> _campaigns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string CampaignId, string NationId)> _seatsByTokenHash = new(StringComparer.Ordinal);
    private readonly List<RecoveryIssue> _issues = new();
    private readonly List<string> _recovered = new();
    private readonly Dictionary<string, IReadOnlyList<(int Seq, string StateHash)>> _traces = new(StringComparer.Ordinal);

    public GameHost(GameDataRepository repository)
        : this(repository, dataDirectory: null)
    {
    }

    public GameHost(GameDataRepository repository, string? dataDirectory)
    {
        _repository = repository;
        _dataDirectory = dataDirectory;
        if (dataDirectory is not null)
        {
            Reopen();
        }
    }

    public IReadOnlyList<RecoveryIssue> RecoveryIssues => _issues.ToArray();

    public IReadOnlyList<string> RecoveredCampaignIds => _recovered.ToArray();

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
            campaign = CampaignHost.Start(campaignId, options, seatTokens, _repository, store);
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

    public IReadOnlyList<CampaignInfo> ListCampaigns()
    {
        _gate.Wait();
        try
        {
            return _campaigns.Values.Select(campaign => campaign.Info).OrderBy(info => info.CampaignId, StringComparer.Ordinal).ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public CampaignSnapshot? Snapshot(string campaignId)
    {
        _gate.Wait();
        try
        {
            return _campaigns.TryGetValue(campaignId, out var campaign) ? campaign.Snapshot : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    internal CampaignHost Campaign(string campaignId) => _campaigns[campaignId];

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

    public CityView? City(string seatToken, string cityId) =>
        WithSeat(seatToken, (campaign, _) => campaign.City(cityId));

    public ForceView? Force(string seatToken, string unitId) =>
        WithSeat(seatToken, (campaign, _) => campaign.Force(unitId));

    public EventsView Events(string seatToken, int sinceSeq) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.Events(nationId, sinceSeq));

    public PlanResult<MovesView> Moves(string seatToken, string unitId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.Moves(nationId, unitId));

    public PlanResult<AttackOptionsView> CheckAttack(string seatToken, string attackerId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.CheckAttack(nationId, attackerId));

    public PlanResult<CityOrdersView> CityOrders(string seatToken, string cityId) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.CityOrders(nationId, cityId));

    public PlanResult<TaxPreviewView> TaxPreview(string seatToken, int rate) =>
        WithSeat(seatToken, (campaign, nationId) => campaign.TaxPreview(nationId, rate));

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

    public async Task<OrderOutcome> AutoPassAsync(
        string seatToken,
        string? requestId,
        CancellationToken cancellationToken)
    {
        var (campaignId, nationId) = await FindSeatAsync(seatToken, cancellationToken).ConfigureAwait(false);
        var campaign = await FindCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false);
        return await campaign.AutoPassAsync(nationId, requestId, cancellationToken).ConfigureAwait(false);
    }

    private static IEnumerable<(string NationId, string Hash)> TokenHashes(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens) =>
        options.Seats
            .Where(pair => pair.Value != SeatKind.Computer)
            .Select(pair => (pair.Key, seatTokens.TryGetValue(pair.Key, out var token)
                ? TokenHash.Of(token)
                : throw new ArgumentException($"Seat '{pair.Key}' has no token.", nameof(seatTokens))));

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
                var campaign = CampaignHost.Recover(store, _repository);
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
}
