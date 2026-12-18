namespace IC2.Host.Orders;

public sealed record OrderOutcome(
    bool Accepted,
    string? Verb,
    string? Code,
    string? Message,
    IReadOnlyList<string> Lines,
    IReadOnlyList<string> EventKinds,
    int Seq,
    string? StateHash,
    string? RequestId);
