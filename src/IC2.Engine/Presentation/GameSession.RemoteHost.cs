using System.Diagnostics.CodeAnalysis;
using IC2.Engine.Core;
using IC2.Engine.Model;

namespace IC2.Engine.Presentation;

public sealed partial class GameSession
{
    public CommandResult? LastOrderResult { get; private set; }

    public TacticalBattleOrderResult? LastBattleOrderResult { get; private set; }

    public bool TryBuildSaveGame([NotNullWhen(true)] out SaveGame? save, [NotNullWhen(false)] out string? refusal)
    {
        if (_undoConclusion is not null)
        {
            save = null;
            refusal = "Acknowledge or Undo the battle result before saving.";
            return false;
        }

        // T126: an AI seat's turn is in progress behind an open battle; the continuation is not saved, so nothing is.
        if (_lap is not null)
        {
            save = null;
            refusal = "Finish the battle first: the turn is in progress.";
            return false;
        }

        if (_pendingPeaceTreatyOffers.Count > 0)
        {
            save = null;
            refusal = "Answer the pending peace treaty offer (peace-yes / peace-no) before saving.";
            return false;
        }

        if (_battle is { CanSave: false })
        {
            save = null;
            refusal = "Save at the start of a half-round, before giving any battle order.";
            return false;
        }

        var observer = ObserverStrategistNationId is not null ? CaptureObserverCheckpoint() : null;
        if (ObserverStrategistNationId is not null && observer is null)
        {
            save = null;
            refusal = "The active Strategist cannot provide a save checkpoint.";
            return false;
        }

        save = BuildSaveGame(observer);
        refusal = null;
        return true;
    }
}
