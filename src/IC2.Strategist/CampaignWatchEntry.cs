using IC2.Engine.Presentation;

namespace IC2.Experiments;

/// <summary>A numerical replay receipt and the fresh-start configuration that produced it.</summary>
public sealed record CampaignWatchEntry(string Nation, ulong Seed, int Round, string? FinalStateHash,
    string? Key = null, CampaignProfile? Profile = null, CampaignRules? Rules = null,
    string Outcome = "Won", int FinalTowns = 334, int PeakTowns = 334,
    string ReplayStatus = "Verified", string? Engine = null)
{
    public string Id => Key ?? Nation;
    public bool IsVerifiedWin => Outcome == "Won" && FinalStateHash is not null && ReplayStatus == "Verified";

    public CampaignTrial Start(string information = "player") => new(Nation, Seed, Profile ?? new("standard"),
        Rules ?? new("map", information, false, "legacy"));

    public string ResultLabel => Outcome == "Won" ? "Verified conquest" : "Verified finish";

    public string RuleLabel => Rules is null || Rules.ComputerPeace == "legacy" ? "Historical map" :
        Rules.ComputerBattles == "formula" && Rules.RepeatTurn ? "Standard rules" : "Map variant";

    public static IEnumerable<CampaignWatchEntry> WatchOrder(IEnumerable<CampaignWatchEntry> entries) =>
        entries.OrderByDescending(entry => entry.IsVerifiedWin);

    public bool Matches(GameSession session, string hash) => ReplayStatus == "Verified" && FinalStateHash == hash
        && session.IsGameOver && session.State.Calendar.TurnIndex == Round
        && (session.ObserverStrategistFall?.Seat.EndCityCount ?? session.State.CountCitiesOwnedBy(Nation)) == FinalTowns;
}

public sealed record JointCampaignStart(string Pair, ulong Seed, CampaignProfile Profile, CampaignRules Rules);
