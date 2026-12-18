using System.Text.Json.Nodes;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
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

    CampaignStatusView Status(string seatToken);

    MapView Map(string seatToken, int x, int y, int width, int height);

    IReadOnlyList<NationRow> Nations(string seatToken);

    IReadOnlyList<ArmyRow> Armies(string seatToken, string? nationId);

    IReadOnlyList<FleetRow> Fleets(string seatToken, string? nationId);

    IReadOnlyList<CityRow> Cities(string seatToken, string? nationId);

    NationView? Nation(string seatToken, string nationId);

    CityView? City(string seatToken, string cityId);

    ForceView? Force(string seatToken, string unitId);

    EventsView Events(string seatToken, int sinceSeq);

    PlanResult<MovesView> Moves(string seatToken, string unitId);

    PlanResult<AttackOptionsView> CheckAttack(string seatToken, string attackerId);

    PlanResult<CityOrdersView> CityOrders(string seatToken, string cityId);

    PlanResult<TaxPreviewView> TaxPreview(string seatToken, int rate);
}

public interface ICampaignAdminApi
{
    Task<CampaignInfo> CreateCampaignAsync(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        CancellationToken cancellationToken);

    IReadOnlyList<CampaignInfo> ListCampaigns();
}
