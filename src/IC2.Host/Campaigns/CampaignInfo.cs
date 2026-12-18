namespace IC2.Host.Campaigns;

public sealed record CampaignInfo(
    string CampaignId,
    string ScenarioId,
    IReadOnlyDictionary<string, SeatKind> Seats,
    int TurnIndex,
    string? ActiveNationId,
    bool IsGameOver);
