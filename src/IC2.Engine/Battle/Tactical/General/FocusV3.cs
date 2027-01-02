using IC2.Engine.Model;
using static IC2.Engine.Battle.Tactical.General.ImprovedComputerGeneral;

namespace IC2.Engine.Battle.Tactical.General;

/// <summary>Compare coordinated objectives through the next enemy reply, then play only the winning plan.</summary>
public sealed class FocusV3(bool playerReports = false) : ITacticalGeneral
{
    internal bool UsesPlayerReports => playerReports;

    // Use a deterministic central draw for each exchange. Never inspect or advance the game's random stream.
    private sealed class Forecast : IBattleDraws
    {
        public int Random(int n) => n / 2;
    }

    private readonly ComputerGeneral _opponent = new();
    private readonly Forecast _forecast = new();

    public TacticalBattleState Place(TacticalBattleState state, TacticalContext context, IBattleDraws draws) =>
        Execute(state, context, draws, null, playerReports);

    public TacticalBattleState Move(TacticalBattleState state, TacticalContext context, IBattleDraws draws)
    {
        var preview = TacticalContext.From(context.Ruleset);
        var start = playerReports ? BattleSight.Estimate(state) : state with { Log = ValueList<TacticalEvent>.Empty };
        var side = state.SideToMove;
        var best = Plans(start, preview).MaxBy(plan =>
        {
            var attack = Execute(start, preview, _forecast, plan);
            var after = TacticalHalfRound.End(attack, preview, _forecast);
            if (!after.IsOver)
            {
                var response = _opponent.Move(after, preview, _forecast);
                after = TacticalHalfRound.End(response, preview, _forecast);
            }
            return Score(after, side);
        });
        return Execute(state, context, draws, best, playerReports);
    }

    private static double Score(TacticalBattleState state, int side)
    {
        double score = 0;
        for (var i = 0; i < state.Slots.Count; i++)
        {
            var u = state.Slots[i];
            if (!u.IsLive) continue;
            // Value troop count first, with a premium for quality and morale.
            var value = u.Troops * (1 + (u.Quality * 10 + u.Morale) / 160.0);
            score += state.SideOf(i) == side ? 1.25 * value : -value;
        }
        if (state.IsOver) score += state.HasLiveUnit(side) ? 1e7 : -1e7;
        return score;
    }

    private static IEnumerable<Plan?> Plans(TacticalBattleState state, TacticalContext context)
    {
        yield return null; // V2 wins ties, including quiet approaches.
        var live = Enumerable.Range(0, state.Slots.Count).Where(i => state.Slots[i].IsLive);
        var own = live.Where(i => state.SideOf(i) == state.SideToMove).Select(i => state.Slots[i]).ToArray();
        int Support(TacticalSlot target) => own.Count(u =>
            Math.Max(Math.Abs(u.X - target.X), Math.Abs(u.Y - target.Y))
                <= u.Moves + (u.Shots > 0 ? context.RangeOf(u.Type) - 1 : 0));
        var targets = live.Where(i => state.SideOf(i) != state.SideToMove)
            .Select(i => (Slot: i, Count: Support(state.Slots[i])))
            .Where(t => t.Count > 0).OrderByDescending(t => Math.Min(4, t.Count))
            .ThenBy(t => state.Slots[t.Slot].Troops).Take(3);
        foreach (var target in targets) yield return new Plan(Manoeuvre.Concentrate, target.Slot);
        yield return new Plan(Manoeuvre.Assault);
        // Stop offering passive plans at the same pursuit threshold as v2.
        if (state.Counter < 20)
        {
            yield return new Plan(Manoeuvre.Hold);
            yield return new Plan(Manoeuvre.Screen);
        }
    }
}
