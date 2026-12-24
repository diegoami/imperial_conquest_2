using IC2.Engine.Model;
using IC2.Engine.Presentation;

namespace IC2.Host.Campaigns;

public sealed record CampaignSnapshot(
    string CampaignId,
    int Seq,
    GameState State,
    World World,
    Ruleset Ruleset,
    string? ActiveNationId,
    bool IsGameOver,
    TacticalBattleView? OpenBattle,
    IReadOnlyDictionary<string, PendingPeaceOffer> PendingPeaceOffers,
    PendingDiplomaticOffer? PendingOffer,
    IReadOnlyDictionary<string, SeatState> Seats,
    bool IsPaused = false,
    bool TacticalBattles = false);
