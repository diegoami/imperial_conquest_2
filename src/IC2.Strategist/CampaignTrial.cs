using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;

namespace IC2.Experiments;

public sealed record CampaignProfile(string Name, string Preservation = "standard", string? Tune = null)
{
    public ArmyPreservation Mode => Preservation switch
    {
        "standard" => ArmyPreservation.Standard,
        "conservative" => ArmyPreservation.Conservative,
        "guarded" => ArmyPreservation.Guarded,
        _ => throw new ArgumentException($"Unknown army preservation mode '{Preservation}'."),
    };
}

public sealed record CampaignRules(string ComputerBattles = "formula", string Information = "player",
    bool RepeatTurn = true, string ComputerPeace = "auto")
{
    public bool PlayerReports => Information != "full";
    public bool BattleReports => Information == "player";

    public void Apply(GameSession session)
    {
        session.ObserverTacticalBattles = true;
        session.StrategistImprovedGeneral = true;
        session.StrategistTacticalPolicy = new FocusV3(BattleReports);
        session.ComputerBattles = ComputerBattles switch
        {
            "formula" => ComputerBattleMode.Formula,
            "map" => ComputerBattleMode.Map,
            _ => throw new ArgumentException($"Unknown computer battle resolution '{ComputerBattles}'."),
        };
        session.RepeatInterruptedTurn = RepeatTurn;
        session.LegacyMapPeace = ComputerPeace == "legacy" && session.ComputerBattles == ComputerBattleMode.Map;
        if (ComputerPeace != "auto" && !session.LegacyMapPeace || Information is not ("full" or "player" or "campaign"))
            throw new ArgumentException("Invalid information or computer peace rules.");
        session.StrategicUndoEnabled = false;
    }
}

/// <summary>Portable fresh-start configuration shared by the experiment tool and both Watch menus.</summary>
public sealed record CampaignTrial(string Nation, ulong Seed, CampaignProfile Profile, CampaignRules Rules,
    string? Pair = null, bool Solo = false, bool JointAlliance = false)
{
    public string[] Nations()
    {
        ArgumentNullException.ThrowIfNull(Profile);
        ArgumentNullException.ThrowIfNull(Rules);
        var pair = Pair is null ? null : CampaignPair.Find(Pair);
        if (Seed == 0 || string.IsNullOrWhiteSpace(Profile.Name) || pair is not null && pair.First != Nation
            || pair is null && (Solo || JointAlliance) || Solo && JointAlliance)
            throw new ArgumentException("Invalid seed, profile or campaign pair.");
        _ = ObserverStrategist.Settings(Profile.Mode, Profile.Tune);
        return pair is null || Solo ? [Nation] : [Nation, pair.Second];
    }

    public GameSession CreateObserver(ResolvedScenario opening, Action<string, string>? recordOrder = null,
        Func<string, IReadOnlyList<string>>? recordedOrders = null)
    {
        var nations = Nations();
        var scenario = opening.Scenario with
        {
            Seats = ValueList.From(opening.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
        };
        var session = new GameSession(opening.World, opening.Ruleset, scenario, seedOverride: Seed,
            pair: Pair is null ? null : CampaignPair.Find(Pair), jointAlliance: JointAlliance);
        Rules.Apply(session);
        foreach (var nation in nations)
        {
            if (recordedOrders is not null)
                session.SetObserverStrategist(nation, submit =>
                {
                    foreach (var line in recordedOrders(nation)) submit(line);
                });
            else
                ObserverStrategist.Attach(session, nation, preservation: Profile.Mode, playerReports: Rules.PlayerReports,
                    campaignOnly: !Rules.BattleReports, tune: Profile.Tune,
                    recordOrder: recordOrder is null ? null : line => recordOrder(nation, line));
        }
        return session;
    }
}
