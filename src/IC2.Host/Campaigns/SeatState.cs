namespace IC2.Host.Campaigns;

public sealed record SeatState(
    string NationId,
    SeatKind Kind,
    bool IsEngineHuman,
    bool Eliminated,
    bool IsActive)
{
    public bool HasFallen => Kind != SeatKind.Computer && (!IsEngineHuman || Eliminated);
}
