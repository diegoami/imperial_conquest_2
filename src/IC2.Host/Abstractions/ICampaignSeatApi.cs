using System.Text.Json.Nodes;
using IC2.Host.Campaigns;
using IC2.Host.Orders;

namespace IC2.Host.Abstractions;

public interface ICampaignSeatApi
{
    Task<OrderOutcome> SubmitOrderAsync(
        string seatToken,
        string? verb,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken);

    CampaignSnapshot? Snapshot(string campaignId);
}

public interface ICampaignAdminApi
{
    Task<CampaignInfo> CreateCampaignAsync(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        CancellationToken cancellationToken);

    IReadOnlyList<CampaignInfo> ListCampaigns();
}
