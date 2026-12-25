using IC2.Engine.Model;

namespace IC2.Engine.Economy;

/// <summary>
/// The supply→strategic-morale rule and the weekly moves recomputation that runs alongside it —
/// <c>docs/task-catalogue.md</c> "T08 Economy, supply, and purses", Done-when 11 and 12.
/// Transcribed from <c>docs/investigations/thracia-supply-morale.md</c>, not re-derived.
/// </summary>
/// <remarks>
/// <para>
/// <strong>[confirmed]</strong>, <c>FUN_004514ec</c>: supply percentage is computed <em>after</em> that
/// turn's consumption; <c>pct &lt; 10</c> → morale <c>−2</c>, floored at 51, and one fewer move;
/// <c>10 ≤ pct ≤ 15</c> → no change (a deliberate dead band); <c>pct &gt; 15</c> → morale <c>+1</c>,
/// only while morale is below 70 (at or above 70 it is left untouched). Base moves are <c>10 − min(5, troops / 20000)</c>, recomputed fresh every turn — not
/// decremented from the previous turn's stored value — before the decay penalty is applied.
/// </para>
/// <para>
/// <strong>Only the strategic army morale (<see cref="Model.ArmyState.Morale"/>, army record <c>+14</c>)
/// is written here.</strong> The per-unit tactical morale array is a different field entirely and must
/// never appear in this file — <c>docs/design-audit.md</c> §2.9. This is also deliberately not shared
/// with T14's fleet-condition attrition: the two rules differ in trigger (a percentage here, an absolute
/// zero there), decay shape (deterministic here, <c>−random(0..1)</c> there), floor (51 here, none
/// there), regeneration (a free <c>+1</c>/turn here, none — only paid repair — there) and applicability
/// (every army, every turn, here; only a fleet at sea there). See the comparison table in
/// <c>docs/investigations/thracia-supply-morale.md</c>.
/// </para>
/// </remarks>
public static class SupplyMoraleRule
{
    /// <summary>
    /// FUN_0044AAB4's reference allowance for the "has acted" query, shared by
    /// faithful AI and End-turn warnings. Deliberately retains the original's
    /// supplies * troops / numerator expression, which differs from the weekly
    /// tick's percentage calculation. This is a query, never a move reset.
    /// </summary>
    public static int MovesForActionCheck(ArmyState army, Ruleset ruleset)
    {
        var troops = Math.Max(1, army.TotalTroops);
        var moves = BaseMoves(troops, ruleset);
        var supplyTest = (long)army.SupplyTons * troops / ruleset.Economy.SupplyPercentNumerator;
        if (supplyTest < ruleset.Economy.SupplyMorale.DecayThresholdPercent)
            moves -= ruleset.Economy.SupplyMorale.MovesPenaltyOnDecay;
        return moves;
    }

    /// <summary>The outcome of applying one turn's supply→morale rule to one army.</summary>
    /// <param name="SupplyTonsAfterConsumption">The army's supply stock after this turn's consumption.</param>
    /// <param name="SupplyPercent">The supply percentage the rule below was decided from.</param>
    /// <param name="Morale">The army's strategic morale after this turn, written only by the decay/regain branches; unchanged in the dead band or at/above the ceiling.</param>
    /// <param name="Moves">The army's recomputed moves for this turn.</param>
    public sealed record Outcome(int SupplyTonsAfterConsumption, int SupplyPercent, int Morale, int Moves);

    /// <summary>
    /// Computes the base weekly moves cap, before the supply-decay penalty:
    /// <c>10 − min(5, troops / 20000)</c>.
    /// </summary>
    /// <param name="ruleset">
    /// Supplies <see cref="SupplyMoraleRules.BaseMovesMax"/>, <see cref="SupplyMoraleRules.MovesReductionCap"/>
    /// and <see cref="SupplyMoraleRules.MovesTroopDivisor"/> — never a C# literal.
    /// </param>
    public static int BaseMoves(int troops, Ruleset ruleset)
    {
        ArgumentNullException.ThrowIfNull(ruleset);
        var rules = ruleset.Economy.SupplyMorale;
        return rules.BaseMovesMax - Math.Min(rules.MovesReductionCap, troops / rules.MovesTroopDivisor);
    }

    /// <summary>
    /// Applies the morale rule to an already-computed supply percentage, returning the morale and the
    /// moves penalty (0 or <see cref="SupplyMoraleRules.MovesPenaltyOnDecay"/>) it triggers. Pure with
    /// respect to <paramref name="currentMorale"/> and <paramref name="supplyPercent"/> alone.
    /// </summary>
    /// <param name="currentMorale">The army's morale before this turn's rule runs. Not itself validated.</param>
    /// <param name="supplyPercent">The supply percentage, computed after this turn's consumption.</param>
    /// <param name="ruleset">Supplies every constant of the rule - never a C# literal.</param>
    /// <returns>The new morale and the moves penalty.</returns>
    /// <remarks>
    /// Issue #2220 / OpenIC2 matched <c>SupplyArmy</c>: the original writes morale only on its two
    /// active branches: <c>fed &lt; 10</c> applies <c>max(floor, morale - decay)</c>, and
    /// <c>fed &gt; 15 &amp;&amp; morale &lt; ceiling</c> adds the regen amount. In the dead band, and
    /// when regen is already at/above the ceiling, the stored morale is left untouched - including a
    /// value outside <c>[floor, ceiling]</c> from an imported save or tactical battle.
    /// </remarks>
    public static (int Morale, int MovesPenalty) ApplyToMorale(int currentMorale, int supplyPercent, Ruleset ruleset)
    {
        ArgumentNullException.ThrowIfNull(ruleset);
        var rules = ruleset.Economy.SupplyMorale;

        if (supplyPercent < rules.DecayThresholdPercent)
        {
            return (Math.Max(rules.MoraleFloor, currentMorale - rules.DecayAmount), rules.MovesPenaltyOnDecay);
        }

        if (supplyPercent > rules.DeadBandUpperPercent && currentMorale < rules.MoraleCeiling)
        {
            return (currentMorale + rules.RegenAmount, 0);
        }

        return (currentMorale, 0);
    }

    /// <summary>
    /// Runs the full per-turn rule for one army: consumption, the resulting supply percentage, the
    /// morale write, and the recomputed moves — the same sequence <c>FUN_004514ec</c> runs, in the same
    /// order.
    /// </summary>
    /// <param name="troops">The army's total troop count, floored at 1 — matching the original's own
    /// troop-counting helper, which floors at 1 so a (transient) zero-troop army never divides by zero.</param>
    /// <param name="currentSupplyTons">The army's supply stock before this turn's consumption.</param>
    /// <param name="currentMorale">The army's morale before this turn.</param>
    /// <param name="isEmbarked">Whether the army is aboard a fleet (the flat-rate consumption case).</param>
    /// <param name="seasonIndex">The pre-advance season — see <see cref="SupplyConsumption.ArmyFieldConsumption"/>.</param>
    /// <param name="ruleset">Supplies every constant — never a C# literal.</param>
    public static Outcome ApplyTurn(
        int troops,
        int currentSupplyTons,
        int currentMorale,
        bool isEmbarked,
        int seasonIndex,
        Ruleset ruleset)
    {
        ArgumentNullException.ThrowIfNull(ruleset);
        var flooredTroops = Math.Max(1, troops);

        var consumption = isEmbarked
            ? SupplyConsumption.ArmyEmbarkedConsumption(flooredTroops, ruleset)
            : SupplyConsumption.ArmyFieldConsumption(flooredTroops, seasonIndex, ruleset);

        var supplyAfter = SupplyConsumption.ApplyConsumption(currentSupplyTons, consumption);
        var pct = SupplyCapacity.PercentFull(supplyAfter, flooredTroops, ruleset);

        var baseMoves = BaseMoves(flooredTroops, ruleset);
        var (morale, movesPenalty) = ApplyToMorale(currentMorale, pct, ruleset);

        return new Outcome(supplyAfter, pct, morale, baseMoves - movesPenalty);
    }
}
