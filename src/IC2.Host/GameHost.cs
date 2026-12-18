using System.Text.Json.Nodes;
using IC2.Engine.Serialization;
using IC2.Host.Abstractions;
using IC2.Host.Campaigns;
using IC2.Host.Orders;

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
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, CampaignHost> _campaigns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string CampaignId, string NationId)> _seatsByToken = new(StringComparer.Ordinal);

    public GameHost(GameDataRepository repository)
    {
        _repository = repository;
    }

    public async Task<CampaignInfo> CreateCampaignAsync(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        CancellationToken cancellationToken)
    {
        var campaign = CampaignHost.Start(CampaignIds.NewId(), options, seatTokens, _repository);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var external = campaign.Authority.Seats.Where(pair => pair.Value.IsExternal).ToArray();
            foreach (var (nationId, _) in external)
            {
                if (_seatsByToken.ContainsKey(seatTokens[nationId]))
                {
                    throw new ArgumentException("The token is already used by another seat.", nameof(seatTokens));
                }
            }

            foreach (var (nationId, _) in external)
            {
                _seatsByToken.Add(seatTokens[nationId], (campaign.CampaignId, nationId));
            }

            _campaigns.Add(campaign.CampaignId, campaign);
            return campaign.Info;
        }
        finally
        {
            _gate.Release();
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

    private async Task<(string CampaignId, string NationId)> FindSeatAsync(string seatToken, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return _seatsByToken.TryGetValue(seatToken, out var seat)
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