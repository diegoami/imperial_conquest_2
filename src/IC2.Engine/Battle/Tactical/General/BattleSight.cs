using IC2.Engine.Model;

namespace IC2.Engine.Battle.Tactical.General;

/// <summary>What Focus can estimate from a battle window. The live state is never replaced.</summary>
public static class BattleSight
{
    // One representative per displayed tier, including both clamped ends.
    public static int OwnMorale(int morale) => 31 + 8 * Math.Clamp((morale - 27) / 8, 0, 5);
    public const int EnemyQuality = 6;
    public const int EnemyMorale = 80;

    public static TacticalBattleState Estimate(TacticalBattleState board) => board with
    {
        Log = ValueList<TacticalEvent>.Empty,
        Slots = ValueList.From(board.Slots.Select((u, i) => !u.IsLive ? TacticalSlot.Empty :
            board.SideOf(i) == board.SideToMove ? u with { Morale = OwnMorale(u.Morale) } :
                u with { Quality = EnemyQuality, Morale = EnemyMorale, Moves = 0, Target = TacticalSlot.NoTarget, Origin = 0 })),
    };
}
