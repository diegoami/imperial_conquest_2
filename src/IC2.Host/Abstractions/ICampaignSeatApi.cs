using System.Text.Json.Nodes;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Orchestration;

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

    CityTable CityTable(string seatToken, CityQuery query);

    TurnDigestView? TurnDigest(string seatToken);

    SubmittedOrdersView SubmittedOrders(string seatToken, int? sinceSeq, string? requestId);

    OrderOutcome? ExecutedOrder(string seatToken, string requestId);

    CityView? City(string seatToken, string cityId);

    ForceView? Force(string seatToken, string unitId);

    EventsView Events(string seatToken, int sinceSeq, bool includeNews = true);

    PlanResult<MovesView> Moves(string seatToken, string unitId, bool compact = false);

    PlanResult<AttackOptionsView> CheckAttack(string seatToken, string attackerId);

    PlanResult<CityOrdersView> CityOrders(string seatToken, string cityId);

    PlanResult<TaxPreviewView> TaxPreview(string seatToken, int rate);

    RulesView Rules(string seatToken, string? topic);

    BattleView Battle(string seatToken);

    Task<OrderOutcome> SubmitBattleOrderAsync(
        string seatToken,
        string? action,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken);
}

public interface ICampaignAdminApi
{
    Task<CampaignInfo> CreateCampaignAsync(
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        CancellationToken cancellationToken);

    IReadOnlyList<CampaignInfo> ListCampaigns();

    IReadOnlyList<ScenarioInfo> Scenarios();

    CampaignTurnView Turns(string campaignId);

    BattleView BattleOf(string campaignId);

    Task<OrderOutcome> SwitchBattleGeneralAsync(string campaignId, string nationId, CancellationToken cancellationToken);

    IReadOnlyList<FeedEvent> Feed(string campaignId, int afterIndex);

    Task PauseAsync(string campaignId, CancellationToken cancellationToken);

    Task ResumeAsync(string campaignId, CancellationToken cancellationToken);

    Task HandOverSeatAsync(
        string campaignId,
        string nationId,
        SeatKind kind,
        string newToken,
        CancellationToken cancellationToken);

    Task<int> ExpireTurnsAsync(CancellationToken cancellationToken);
    bool DeleteCampaign(string campaignId);
}
