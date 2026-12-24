namespace IC2.Host.Campaigns;

public sealed record SeatAssignment(string NationId, SeatKind Kind)
{
    public bool IsExternal => Kind != SeatKind.Computer;
}
