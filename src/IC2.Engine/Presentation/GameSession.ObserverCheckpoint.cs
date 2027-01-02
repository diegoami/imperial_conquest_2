using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Diplomacy;
using IC2.Engine.Model;
using IC2.Engine.Serialization;

namespace IC2.Engine.Presentation;

public sealed partial class GameSession
{
    private const int ObserverCheckpointVersion = 1;

    private StrategistObserverCheckpoint? CaptureObserverCheckpoint()
    {
        if (_issuingStrategistOrder || !IsObserverMode || _observerStrategistTurns.Count == 0
            || _observerStrategistTurns.Values.Any(driver => driver.SavePlanner is null))
            return null;

        (ObserverTacticalPolicy Policy, bool PlayerReports)? tactical = StrategistTacticalPolicy switch
        {
            null => (ObserverTacticalPolicy.Legacy, false),
            ImprovedComputerGeneral focus => (ObserverTacticalPolicy.FocusV2, focus.UsesPlayerReports),
            FocusV3 focus => (ObserverTacticalPolicy.FocusV3, focus.UsesPlayerReports),
            _ => null,
        };
        if (tactical is not { } general) return null;

        return new StrategistObserverCheckpoint(
            ObserverCheckpointVersion,
            ValueList.From(_observerStrategistTurns.Select(seat => new StrategistSeatCheckpoint(seat.Key, seat.Value.SavePlanner!()))),
            ObserverShowcaseId, _observerCampaignPair?.Id,
            ObserverTacticalBattles, StrategistImprovedGeneral, general.Policy, general.PlayerReports,
            ComputerBattles, LegacyMapPeace, RepeatInterruptedTurn, StrategicUndoEnabled,
            ObserverAutomaticHalfRoundLimit, ObserverStrategistEnding, ValueList.From(_observerStrategistFalls.Values));
    }

    private void RestoreObserverCheckpoint(SaveGame save, StrategistObserverCheckpoint checkpoint,
        Func<GameSession, StrategistSeatCheckpoint, ObserverStrategistDriver> restorePlanner)
    {
        var seats = checkpoint.Seats.Select(seat => seat.NationId).ToHashSet(StringComparer.Ordinal);
        var pair = checkpoint.PairId is { } pairId ? CampaignPair.Find(pairId) : null;
        if (checkpoint.Version != ObserverCheckpointVersion || save.Battle is not null
            || seats.Count != checkpoint.Seats.Count || seats.Count < 1
            || (pair is null ? seats.Count != 1 : seats.Any(id => !pair.Includes(id)))
            || checkpoint.AutomaticHalfRoundLimit < 1
            || seats.Any(id => State.NationById(id) is not { IsBarbarian: false }
                || Scenario.Seats.All(seat => seat.Nation != id))
            || State.Nations.Any(nation => nation.Control == SeatControl.Human && !seats.Contains(nation.Id))
            || (checkpoint.Ending is null && !State.Nations.Any(nation =>
                seats.Contains(nation.Id) && nation is { Control: SeatControl.Human, Eliminated: false })))
            throw new MalformedGameDataException(save.Id, "Invalid Strategist observer checkpoint.");

        _observerCampaignPair = pair;
        ObserverShowcaseId = checkpoint.ShowcaseId;
        ObserverTacticalBattles = checkpoint.TacticalBattles;
        StrategistImprovedGeneral = checkpoint.ImprovedGeneral;
        StrategistTacticalPolicy = checkpoint.TacticalPolicy switch
        {
            ObserverTacticalPolicy.Legacy => null,
            ObserverTacticalPolicy.FocusV2 => new ImprovedComputerGeneral(checkpoint.BattlePlayerReports),
            ObserverTacticalPolicy.FocusV3 => new FocusV3(checkpoint.BattlePlayerReports),
            _ => throw new MalformedGameDataException(save.Id, "Unknown Strategist tactical policy."),
        };
        ComputerBattles = checkpoint.ComputerBattles;
        LegacyMapPeace = checkpoint.LegacyMapPeace;
        RepeatInterruptedTurn = checkpoint.RepeatInterruptedTurn;
        StrategicUndoEnabled = checkpoint.StrategicUndoEnabled;
        ObserverAutomaticHalfRoundLimit = checkpoint.AutomaticHalfRoundLimit;
        ObserverStrategistEnding = checkpoint.Ending;
        _gameOver = checkpoint.Ending is not null;

        foreach (var seat in checkpoint.Seats)
            _observerStrategistTurns.Add(seat.NationId, restorePlanner(this, seat));
        ObserverStrategistNationId = checkpoint.Seats[0].NationId;
        foreach (var fall in checkpoint.Falls)
            _observerStrategistFalls.Add(fall.Seat.NationId, fall);
    }
}
