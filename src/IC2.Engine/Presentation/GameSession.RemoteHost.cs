using System.Diagnostics.CodeAnalysis;
using IC2.Engine.Core;
using IC2.Engine.Model;

namespace IC2.Engine.Presentation;

public sealed partial class GameSession
{
    public CommandResult? LastOrderResult { get; internal set; }

    public TacticalBattleOrderResult? LastBattleOrderResult { get; internal set; }

    public bool TryBuildSaveGame([NotNullWhen(true)] out SaveGame? save, [NotNullWhen(false)] out string? refusal)
    {
        if (_undoConclusion is not null)
        {
            save = null;
            refusal = "Acknowledge or Undo the battle result before saving.";
            return false;
        }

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

        save = BuildSaveGame();
        refusal = null;
        return true;
    }
}
