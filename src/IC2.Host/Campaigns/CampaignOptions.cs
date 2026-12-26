using IC2.Engine.Presentation;

namespace IC2.Host.Campaigns;

public sealed record CampaignOptions(
    string? ScenarioId,
    ulong? Seed,
    IReadOnlyDictionary<string, SeatKind> Seats,
    HumanBattleMode Battles = HumanBattleMode.Tactical,
    string? OpeningSavePath = null,
    int? LlmTurnTimeoutSeconds = 600,
    int? HumanTurnTimeoutSeconds = null,
    ComputerBattleMode? ComputerBattles = null,
    bool? RepeatInterruptedTurn = null,
    bool LegacyMapPeace = false);
