using IC2.Engine.Battle.Commands;
using IC2.Engine.Cities.Capture;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Movement.Commands;
using IC2.Engine.Strength;
using static IC2.Engine.Ai.AiFormat;

namespace IC2.Engine.Ai;

/// <summary>
/// The original AI's per-army target tree, ported from
/// <c>2026-10-07-strategic-ai-turn.md</c> §3.3 and §3.5 [confirmed: decompile]. For every AI army with
/// moves left, three scorers run and a verbatim decision picks one of four outcomes: attack a city,
/// attack an enemy army, run to hire mercenaries (then defend or chase), or move to a resupply city. If
/// the chosen action produced no movement, the garrison fallback (<c>FUN_0044ebe8</c>, §3.5) chooses a
/// next destination.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Pure functions, never side-effecting.</strong> Every scorer takes the relevant slice of the
/// state and returns a small bundle. <see cref="AiMilitaryPhase"/> is the only thing that turns the
/// decision into a command, and it does so through the existing <see cref="Movement.Commands.MoveArmyCommand"/>,
/// <see cref="Battle.Commands.BesiegeCityCommand"/> and <see cref="Battle.Commands.AttackArmyCommand"/>
/// commands — the "Movement is unchanged" hazard the task entry names. This file never invents a
/// mover or a command.
/// </para>
/// <para>
/// <strong>Where the thresholds live.</strong> Every literal in the scorers and the decision is read off
/// <see cref="AiWeightsRules"/>: the <c>strength×110</c> numerator, the city-scorer's region halving and
/// two doublings, the 1000-cap on the army scorer and its +1000 weaker-within bonus, the 100-threshold
/// and the resupply city's −20/+20 adjustments. The values are ruleset data so a future ruleset can
/// re-tune them, and the file is checked in alongside the only relevant numeric (none).
/// </para>
/// <para>
/// <strong>The region table is per-city, on the ruleset.</strong> <see cref="Model.GameState.Cities"/> is
/// not in T156's Owns, so a per-city region id lives in <see cref="AiWeightsRules.CityRegionById"/> as
/// a list of <see cref="AiCityRegionAssignment"/>. A shipped world ships an empty list — every city is
/// implicitly in region 0 — so the region-halving term never fires in play, exactly as T156's
/// committed data shape intends. Tests populate the list to pin the term.
/// </para>
/// </remarks>
public static class AiArmyTargetTree
{
    /// <summary>
    /// The original's <c>FUN_0044a930</c> — assault strength: <c>Σ troops ×N for archers, else ×1</c>,
    /// divided by the ruleset's <see cref="SiegeRules.PowerDivisor"/>, times <paramref name="morale"/>.
    /// <see cref="SiegeStrength.Attacker"/> reproduces the same arithmetic, reading the archer weight
    /// from <see cref="SiegeRules.ArcherStrengthMultiplier"/>; the two would diverge if the ruleset
    /// ever set the multiplier to something other than 3, which the shipped ruleset does not.
    /// </summary>
    public static int AssaultStrength(ArmyState army, Ruleset ruleset, string archerUnitTypeId) =>
        SiegeStrength.Attacker(army.Units, army.Morale, ruleset, archerUnitTypeId);

    /// <summary>
    /// The original's <c>FUN_0044a98c</c> — city defence, exactly as
    /// <see cref="CompleteDefenderStrength.Compute"/> produces it (the garrison addend included). The
    /// attacker's score = <c>strength×110 / cityDefense</c>, so the complete attacker-independent defense is shared with the siege
    /// resolver. The city scorer applies the attacking nation's allegiance adjustment separately.
    /// </summary>
    public static int CityDefense(
        CityState city,
        Ruleset ruleset,
        GameState state)
    {
        ArgumentNullException.ThrowIfNull(city);
        ArgumentNullException.ThrowIfNull(ruleset);
        ArgumentNullException.ThrowIfNull(state);

        var fortifyOrder = FortifyOrder(ruleset)
            ?? throw new ArgumentException("Ruleset declares no fortify order; cannot compute city defense.", nameof(ruleset));
        var owner = state.NationById(city.Owner)
            ?? throw new ArgumentException($"City '{city.Id}' has unresolvable owner '{city.Owner}'.", nameof(state));

        return CompleteDefenderStrength.Compute(
            city,
            fortifyOrder,
            CapitalOwnership.IsAnyNationsCapital(state, city.Id),
            !string.Equals(city.Owner, city.Allegiance, StringComparison.Ordinal),
            owner,
            ruleset);
    }

    /// <summary>One army's choice: the picked city, the score the scorer produced, and the distance.</summary>
    /// <param name="City">The chosen city, or <see langword="null"/> when nothing qualifies.</param>
    /// <param name="Score">The <c>score + distance</c> term the city scorer returns on a hit.</param>
    /// <param name="Distance">The Chebyshev distance from the army to <paramref name="City"/>.</param>
    public sealed record CityTarget(CityState? City, long Score, int Distance, int Skipped = 0);

    /// <summary>One army's choice: the picked enemy army, the score the scorer produced, and the distance.</summary>
    /// <param name="Army">The chosen army, or <see langword="null"/> when nothing qualifies.</param>
    /// <param name="Score">The selected capped/bonus score plus its distance on a hit.</param>
    /// <param name="Distance">The Chebyshev distance from the deciding army to <paramref name="Army"/>.</param>
    public sealed record ArmyTarget(ArmyState? Army, long Score, int Distance, int Skipped = 0);

    /// <summary>One army's choice: the picked resupply/defence city, its raw score, and the distance.</summary>
    /// <param name="City">The chosen city, or <see langword="null"/> when nothing qualifies.</param>
    /// <param name="Score">The score the scorer returned on a hit; lower is worse (−20 for own capitals, +20 for foreign cities).</param>
    /// <param name="Distance">The Chebyshev distance from the army to <paramref name="City"/>.</param>
    public sealed record ResupplyCity(CityState? City, long Score, int Distance);

    /// <summary>
    /// The original's <c>FUN_0044ece4</c> — the best enemy city for this army to attack, with the
    /// <c>score + distance</c> return value the decision tree compares against
    /// <see cref="AiWeightsRules.CityScoreThreshold"/>.
    /// </summary>
    /// <remarks>
    /// Under the original policy, CAB4 admits a same-geographic city without a successful direct
    /// walk and the static original-world geography controls score halving. Cross-geographic ferry
    /// execution remains the deferred stored-route gap #1405, so that branch keeps the existing
    /// reachable gate. Improved/design mode keeps its direct-walker and configured-city-region policy.
    /// </remarks>
    public static CityTarget ScoreCityTarget(
        AiView view,
        ArmyState army)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);

        var rules = view.Ruleset.Ai;
        var numerator = rules.ArmyTargetStrengthNumerator;
        var halving = rules.CityScoreRegionHalvingDenominator;
        var distThreshold = rules.CityAttackDistanceThreshold;
        var capitalNum = rules.CityAttackCapitalDefenseRatioNumerator;
        var capitalDen = rules.CityAttackCapitalDefenseRatioDenominator;

        var faithfulNavigation = ClassicalArmyNavigation.Applies(view);
        var armyGeography = faithfulNavigation
            ? ClassicalArmyNavigation.Classify(army.X, army.Y) : default;
        var strength = AssaultStrength(army, view.Ruleset, BattleCommandRuleset.ArcherUnitTypeIdIn(view.Ruleset)!);
        var armyRegion = RegionOf(view, army.X, army.Y);

        CityState? best = null;
        var originalWords = view.Ruleset.Flags.AiEconomy == AiEconomyModel.Original;
        var stored = OriginalWordScore.Empty;
        long bestScore = long.MinValue;
        var bestDistance = 0;
        var skipped = 0;

        foreach (var city in view.State.Cities)
        {
            if (string.Equals(city.Owner, army.Nation, StringComparison.Ordinal))
            {
                continue;
            }

            if (!view.IsAtWar(army.Nation, city.Owner))
            {
                // The brief (§3.3) names "cities of nations at war" — a city of a nation this army's
                // nation is at peace with is not a candidate at all, even reachable.
                continue;
            }

            var distance = AiView.Distance(army.X, army.Y, city.X, city.Y);
            if (distance <= 0)
            {
                continue;
            }

            if (faithfulNavigation ? !ClassicalArmyNavigation.TargetEligible(view, army, city.X, city.Y)
                : !IsReachable(view, army, city.X, city.Y))
            {
                skipped++;
                continue;
            }

            var cityDefense = CityDefense(city, view.Ruleset, view.State);
            // FUN_0044ece4: attacker allegiance scales the complete defense before division
            // and both doubling predicates (research 500e521, strategic-ai-regions-resupply §2.2).
            if (string.Equals(army.Nation, city.Allegiance, StringComparison.Ordinal))
            {
                cityDefense = (int)((long)cityDefense
                    * (100 - view.Ruleset.Siege.AttackerIsAllegianceDefenderReductionPercent) / 100);
            }
            if (cityDefense <= 0)
            {
                continue;
            }

            // The verbatim order: numerator × strength / defense − distance, then halve in another region,
            // then double (defense < strength and distance < threshold), then double (capital and
            // cityDefense × num / den < strength). All divisions truncate.
            var score = (numerator * strength) / cityDefense - distance;
            var anotherRegion = faithfulNavigation
                ? ClassicalArmyNavigation.Classify(city.X, city.Y) != armyGeography
                : RegionOf(view, city.X, city.Y) != armyRegion;
            if (anotherRegion)
            {
                score -= score / halving;
            }

            if (cityDefense < strength && distance < distThreshold)
            {
                score *= 2;
            }

            var isCapital = CapitalOwnership.IsAnyNationsCapital(view.State, city.Id);
            if (isCapital && (cityDefense * capitalNum) / capitalDen < strength)
            {
                score *= 2;
            }

            if (originalWords ? stored.IsBeatenBy(unchecked((int)score))
                : score > bestScore || (score == bestScore && string.CompareOrdinal(city.Id, best!.Id) < 0))
            {
                best = city;
                bestScore = score;
                stored = stored.WithWinner(unchecked((int)score), distance);
                bestDistance = originalWords ? stored.Distance : distance;
            }
        }

        return new CityTarget(best, originalWords ? stored.ReturnedScore
            : bestScore == long.MinValue ? 0 : bestScore + bestDistance, bestDistance, skipped);
    }

    /// <summary>
    /// The original's <c>FUN_0044ee60</c> — the best enemy field army for this army to attack. The
    /// score the decision tree compares against <see cref="AiWeightsRules.ArmyScoreThreshold"/> is the
    /// selected capped/bonus term plus its distance returned here.
    /// </summary>
    /// <remarks>
    /// A tie between equal scores goes, under the original AI (<c>flags.aiEconomy = original</c>), to the first
    /// army in <see cref="GameState.Armies"/> order, the original's table order under T240 (T243, #1216, the
    /// owner's decision of 2026-10-30); under the designed AI to the lower army id (T156).
    /// </remarks>
    public static ArmyTarget ScoreArmyTarget(
        AiView view,
        ArmyState army)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);

        var rules = view.Ruleset.Ai;
        var numerator = rules.ArmyTargetStrengthNumerator;
        var halving = rules.CityScoreRegionHalvingDenominator;
        var cap = rules.ArmyScoreCap;
        var weakerBonus = rules.ArmyScoreWeakerWithinBonus;
        var weakerDistThreshold = rules.ArmyScoreWeakerDistanceThreshold;

        var faithfulNavigation = ClassicalArmyNavigation.Applies(view);
        var armyGeography = faithfulNavigation
            ? ClassicalArmyNavigation.Classify(army.X, army.Y) : default;
        var strength = ArmyPower.Compute(army.Units, army.Morale, view.Ruleset);
        var armyRegion = RegionOf(view, army.X, army.Y);
        var firstEqualInTableOrder = view.Ruleset.Flags.AiEconomy == AiEconomyModel.Original;
        var stored = OriginalWordScore.Empty;

        ArmyState? best = null;
        long bestScore = long.MinValue;
        var bestDistance = 0;
        var skipped = 0;

        foreach (var target in view.State.Armies)
        {
            if (string.Equals(target.Nation, army.Nation, StringComparison.Ordinal) || target.IsEmbarked)
            {
                continue;
            }

            if (!view.IsAtWar(army.Nation, target.Nation))
            {
                continue;
            }

            // T84 (bug #366): eliminate the eliminated. Mirrors AiMilitaryPhase.ProposeArmyAttacks.
            if (view.State.NationById(target.Nation)?.Eliminated == true)
            {
                continue;
            }

            var distance = AiView.Distance(army.X, army.Y, target.X, target.Y);
            if (distance <= 0)
            {
                continue;
            }

            // T212: F31C's original same-geography target test does not require the
            // direct walker to reach the target. CAB4 admits a different geography when
            // any own fleet exists; T247 leaves the narrower usable-ferry decision to D9A8.
            if (faithfulNavigation ? !ClassicalArmyNavigation.TargetEligible(view, army, target.X, target.Y)
                : !IsReachable(view, army, target.X, target.Y))
            {
                skipped++;
                continue;
            }

            var theirStrength = ArmyPower.Compute(target.Units, target.Morale, view.Ruleset);
            if (theirStrength <= 0)
            {
                continue;
            }

            var score = (numerator * strength) / theirStrength - distance;
            // T248 (#1628): EE60's EB9C predicate compares coordinate region and coast side,
            // just like the city scorer; nearest-city regions belong to the designed policy.
            var anotherRegion = faithfulNavigation
                ? ClassicalArmyNavigation.Classify(target.X, target.Y) != armyGeography
                : RegionOf(view, target.X, target.Y) != armyRegion;
            if (anotherRegion)
            {
                score -= score / halving;
            }

            var clamped = Math.Min(cap, score);
            if (theirStrength < strength && distance < weakerDistThreshold)
            {
                clamped += weakerBonus;
            }

            // T243 (#1216): the faithful AI keeps the first equal target in table order, as FUN_0044ee60
            // replaces its pick only on a strictly greater score; under classical-faithful T240 makes
            // view.State.Armies that table. The designed AI keeps T156's ID tie-break.
            if (firstEqualInTableOrder ? stored.IsBeatenBy(unchecked((int)clamped))
                : clamped > bestScore || (clamped == bestScore && string.CompareOrdinal(target.Id, best!.Id) < 0))
            {
                best = target;
                bestScore = clamped;
                stored = stored.WithWinner(unchecked((int)clamped), distance);
                bestDistance = firstEqualInTableOrder ? stored.Distance : distance;
            }
        }

        return new ArmyTarget(best, firstEqualInTableOrder ? stored.ReturnedScore
            : bestScore == long.MinValue ? 0 : bestScore + bestDistance, bestDistance, skipped);
    }

    /// <summary>
    /// The original's <c>FUN_0044e670</c> — the resupply or defence city for this army. With
    /// <c>strength = floor(troops / 1000)</c> under the original policy, a city qualifies
    /// when it is an own city whose supply stock is above <c>strength</c>, or — only while at war — a
    /// foreign city of a nation not at war with this one whose stock is above <c>strength + 80</c> while
    /// the army holds more than <c>strength / 5</c> in money. The original minimizes distance minus 20
    /// for an own capital and adds 20 for a foreign city. The maximized negative-distance score therefore
    /// adds 20 for the capital and subtracts 20 for the foreign city. The improved/designed
    /// policy keeps its earlier stock-below and capital-penalty choices. The best score wins; when nothing qualifies, or the winner is a foreign city
    /// whose adjusted distance exceeds <see cref="AiWeightsRules.ResupplyMaxForeignDistance"/>, the nearest
    /// own city is the answer. The designed policy retains its earlier geometric-distance gate.
    /// <see cref="ResupplyCity.City"/> is <see langword="null"/> only when the nation has no own city the
    /// army is not already beside.
    /// </summary>
    /// <remarks>
    /// The faithful raw selector skips only a city on the army's own tile; the designed reachability
    /// policy treats an adjacent city as arrived and continues to skip it.
    /// </remarks>
    public static ResupplyCity ScoreResupplyCity(
        AiView view,
        ArmyState army,
        bool atWar)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);

        var rules = view.Ruleset.Ai;
        var faithful = view.Ruleset.Flags.AiEconomy == AiEconomyModel.Original;
        var strength = army.TotalTroops / rules.ResupplyStrengthTroopsDivisor;

        CityState? best = null;
        long bestScore = long.MinValue;
        var bestDistance = 0;
        var bestIsForeign = false;
        CityState? nearestOwn = null;
        var nearestOwnDistance = int.MaxValue;

        foreach (var city in view.State.Cities)
        {
            var distance = AiView.Distance(army.X, army.Y, city.X, city.Y);
            if (faithful ? distance == 0 : distance <= 1)
            {
                continue;
            }

            var isOwn = string.Equals(city.Owner, army.Nation, StringComparison.Ordinal);
            long score;
            if (isOwn)
            {
                if (distance < nearestOwnDistance
                    || (!faithful && distance == nearestOwnDistance && string.CompareOrdinal(city.Id, nearestOwn!.Id) < 0))
                {
                    nearestOwn = city;
                    nearestOwnDistance = distance;
                }

                if (faithful ? city.SupplyTons <= strength : city.SupplyTons >= strength)
                {
                    continue;
                }

                score = -distance;
                if (CapitalOwnership.IsAnyNationsCapital(view.State, city.Id))
                {
                    score += faithful ? rules.ResupplyCapitalPenalty : -rules.ResupplyCapitalPenalty;
                }
            }
            else
            {
                if (!atWar
                    || view.IsAtWar(army.Nation, city.Owner)
                    || city.SupplyTons <= strength + rules.ResupplyForeignSupplyMargin
                    || army.Money <= strength / rules.ResupplyForeignMoneyDivisor)
                {
                    continue;
                }

                score = -distance + (faithful ? -rules.ResupplyForeignBonus : rules.ResupplyForeignBonus);
            }

            // F670 replaces only on a strict improvement: Original keeps city-table order on a tie
            // (research bc8d720, Ptolemaic positions §3). Improved retains its designed ordinal-ID tie.
            if (score > bestScore
                || (!faithful && score == bestScore && string.CompareOrdinal(city.Id, best!.Id) < 0))
            {
                best = city;
                bestScore = score;
                bestDistance = distance;
                bestIsForeign = !isOwn;
            }
        }

        if (best is null || (bestIsForeign && (long)bestDistance
                + (faithful ? rules.ResupplyForeignBonus : 0) > rules.ResupplyMaxForeignDistance))
        {
            return nearestOwn is null
                ? new ResupplyCity(null, 0, 0)
                : new ResupplyCity(nearestOwn, -nearestOwnDistance, nearestOwnDistance);
        }

        return new ResupplyCity(best, bestScore, bestDistance);
    }

    /// <summary>
    /// The Hazards' "reachable resupply" tier, step 1 (the user's decision of 2026-10-10 on #925). The
    /// original's pick (<see cref="ScoreResupplyCity"/>, including its "nearest own city" answer when
    /// nothing qualifies or the best foreign city is beyond
    /// <see cref="AiWeightsRules.ResupplyMaxForeignDistance"/>) is the destination whenever the
    /// reachability rule does not skip it: an unobstructed state is never overridden. Only when the
    /// original's pick is skipped does the next candidate take over, in score order (score descending,
    /// distance ascending, city id ascending), among the cities <see cref="ScoreResupplyCity"/> considers
    /// (a foreign city beyond the range is not one). <see cref="ResupplyCity.City"/> is
    /// <see langword="null"/> when every one is skipped: the caller then falls through to the garrison
    /// fallback (step 2) and the emergency move (step 3) instead of marching at an unreachable city.
    /// </summary>
    public static ResupplyCity ResolveResupplyCity(
        AiView view,
        ArmyState army,
        bool atWar)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);

        var original = ScoreResupplyCity(view, army, atWar);
        // Owner decision 2026-10-31: the reachable tiers belong to Improved only.
        if (ClassicalArmyNavigation.Applies(view)) return original;
        var terrainCells = view.World.Terrain.View(view.World.Width, view.World.Height);
        if (original.City is { } picked && IsUsableDestination(view, army, picked.X, picked.Y, terrainCells))
        {
            return original;
        }

        var rules = view.Ruleset.Ai;
        var faithful = view.Ruleset.Flags.AiEconomy == AiEconomyModel.Original;
        var strength = army.TotalTroops / rules.ResupplyStrengthTroopsDivisor;
        var candidates = new List<ResupplyCandidate>();

        foreach (var city in view.State.Cities)
        {
            if (IsInsideCity(army, city))
            {
                continue;
            }

            var distance = AiView.Distance(army.X, army.Y, city.X, city.Y);
            var isOwn = string.Equals(city.Owner, army.Nation, StringComparison.Ordinal);
            long score;
            if (isOwn)
            {
                if (faithful ? city.SupplyTons <= strength : city.SupplyTons >= strength)
                {
                    continue;
                }

                score = -distance;
                if (CapitalOwnership.IsAnyNationsCapital(view.State, city.Id))
                {
                    score += faithful ? rules.ResupplyCapitalPenalty : -rules.ResupplyCapitalPenalty;
                }
            }
            else
            {
                if (!atWar
                    || view.IsAtWar(army.Nation, city.Owner)
                    || city.SupplyTons <= strength + rules.ResupplyForeignSupplyMargin
                    || army.Money <= strength / rules.ResupplyForeignMoneyDivisor)
                {
                    continue;
                }

                score = -distance + (faithful ? -rules.ResupplyForeignBonus : rules.ResupplyForeignBonus);
            }

            candidates.Add(new ResupplyCandidate(city, score, distance, !isOwn));
        }

        // Sort: best score first, then nearer first, then city id ascending.
        candidates.Sort((a, b) =>
        {
            var cmp = b.Score.CompareTo(a.Score);
            if (cmp != 0)
            {
                return cmp;
            }

            // Equal scores: city id ascending (Sol's R2 on PR #933), as in ScoreResupplyCity.
            return string.CompareOrdinal(a.City.Id, b.City.Id);
        });

        foreach (var candidate in candidates)
        {
            if (candidate.IsForeign && (long)candidate.Distance
                    + (faithful ? rules.ResupplyForeignBonus : 0) > rules.ResupplyMaxForeignDistance)
            {
                continue;
            }

            if (original.City is { } tried && string.Equals(tried.Id, candidate.City.Id, StringComparison.Ordinal))
            {
                continue;
            }

            if (IsUsableDestination(view, army, candidate.City.X, candidate.City.Y, terrainCells))
            {
                return new ResupplyCity(candidate.City, candidate.Score, candidate.Distance);
            }
        }

        return new ResupplyCity(null, 0, 0);
    }

    private readonly record struct ResupplyCandidate(
        CityState City,
        long Score,
        int Distance,
        bool IsForeign);

    /// <summary>What the tree decided an army should do.</summary>
    /// <remarks>
    /// <para>
    /// The attack kinds encode a movement toward the chosen target when it is not adjacent: the army
    /// phase issues the matching <see cref="Movement.Commands.MoveArmyCommand"/>, or the siege/attack
    /// command when adjacent. The garrison fallback (<c>FUN_0044ebe8</c>) is not a tree outcome: it runs
    /// for an army whose chosen command produced no movement.
    /// </para>
    /// </remarks>
    public enum Kind
    {
        /// <summary>Attack the best enemy city (besiege it when adjacent, march at it otherwise).</summary>
        AttackCity,

        /// <summary>Attack the best enemy field army (attack it when adjacent, march at it otherwise).</summary>
        AttackArmy,

        /// <summary>The mercenary run (<c>FUN_0044e84c</c>), then the <see cref="Continuation"/>.</summary>
        MercenaryRun,

        /// <summary>Move to the resupply/defence city (<c>FUN_0044e670</c>).</summary>
        MoveToResupplyCity,
    }

    /// <summary>What follows the mercenary run (<c>FUN_0044e84c</c>) in the decision.</summary>
    public enum Continuation
    {
        /// <summary>Neither continuation's condition holds; the run is the whole action.</summary>
        None,

        /// <summary>Designed/custom-world legacy city continuation, using the resupply city.</summary>
        DefendResupplyCity,

        /// <summary>Still chase the army target (<c>armyScore &gt;= 71</c>).</summary>
        ChaseArmy,

        /// <summary>Faithful F31C city continuation: march at the enemy-city scorer target.</summary>
        MarchAtCityTarget,
    }

    /// <summary>One army's tree decision.</summary>
    /// <param name="Selected">What the army does this turn.</param>
    /// <param name="TargetCity">The best enemy city (the scorer's pick), or <see langword="null"/>.</param>
    /// <param name="TargetArmy">The best enemy field army (the scorer's pick), or <see langword="null"/>.</param>
    /// <param name="Resupply">The resupply/defence city the scorer picked.</param>
    /// <param name="After">The continuation after the mercenary run; <see cref="Continuation.None"/> for the other kinds.</param>
    public sealed record Decision(
        Kind Selected,
        CityState? TargetCity,
        ArmyState? TargetArmy,
        ResupplyCity? Resupply,
        Continuation After = Continuation.None);

    /// <summary>
    /// One recorded tree decision, written while a test holds a log from <see cref="NewDecisionLog"/>.
    /// The log is the Done-when 6 instrumentation: whenever the tree selected <em>attack the city</em> or
    /// <em>attack the army</em> for an army, an attack or a march toward that target was issued and
    /// accepted that turn.
    /// </summary>
    public sealed record DecisionRecord(
        string NationId,
        string ArmyId,
        int ArmyX,
        int ArmyY,
        Kind Kind,
        string? TargetCityId,
        int TargetCityX,
        int TargetCityY,
        string? TargetArmyId,
        int TargetArmyX,
        int TargetArmyY,
        long CityScore,
        long ArmyScore,
        int CityDistance,
        int ArmyDistance,
        int Skipped,
        int? RouteX = null,
        int? RouteY = null);

    /// <summary>
    /// Installs and returns a fresh decision log for the calling thread. A game runs on one thread, so a
    /// test that plays a game on its own thread sees exactly its own decisions; production code never
    /// installs one and the log stays <see langword="null"/>.
    /// </summary>
    public static List<DecisionRecord> NewDecisionLog()
    {
        var sink = new List<DecisionRecord>();
        _activeLog = sink;
        return sink;
    }

    /// <summary>Removes the calling thread's decision log.</summary>
    public static void ClearDecisionLog() => _activeLog = null;

    [ThreadStatic]
    private static List<DecisionRecord>? _activeLog;

    /// <summary>
    /// The decision tree over the three scorers' results, using Research PR75's corrected
    /// inclusive weak-target boundary for original classical AI. Records the decision in the
    /// calling thread's log when one is installed.
    /// </summary>
    public static Decision Decide(AiView view, ArmyState army, bool atWar)
    {
        var decision = DecideUnlogged(view, army, atWar, out var record);
        _activeLog?.Add(record);
        return decision;
    }

    /// <summary>
    /// The same decision as <see cref="Decide"/>, written to no log: it returns the record
    /// <see cref="Decide"/> would have logged and leaves it to the caller to log it with
    /// <see cref="LogDecision"/> once the decision is going to be carried out. The army phase uses it
    /// for an army that has already marched this turn, which is decided again only to find an attack its
    /// march has brought within reach; a re-evaluation that offers nothing is not a decision of the turn
    /// (the army has spent its march, and the original decides each army once).
    /// </summary>
    public static Decision DecideUnlogged(AiView view, ArmyState army, bool atWar, out DecisionRecord record)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);

        var city = ScoreCityTarget(view, army);
        var armyScore = ScoreArmyTarget(view, army);
        var resupply = ScoreResupplyCity(view, army, atWar);
        var decision = DecideFromScores(view.Ruleset.Ai, army, city, armyScore, resupply,
            originalWeakBoundary: ClassicalArmyNavigation.Applies(view));

        // The destination of a resupply march (MoveToResupplyCity, and the designed mercenary run's
        // legacy resupply continuation) is the Hazards' step 1: the original's pick when the
        // reachability rule does not skip it, else the next reachable candidate, else none, in which case
        // the caller falls through to the garrison fallback and the emergency move. The faithful
        // enemy-city continuation is a different target and never enters this resupply resolver.
        var marchesAtResupply = decision.Selected == Kind.MoveToResupplyCity
            || (decision.Selected == Kind.MercenaryRun && decision.After == Continuation.DefendResupplyCity);
        if (marchesAtResupply && !(ClassicalArmyNavigation.Applies(view) && army.IsEmbarked))
        {
            decision = decision with { Resupply = ResolveResupplyCity(view, army, atWar) };
        }

        record = new DecisionRecord(
            army.Nation,
            army.Id,
            army.X,
            army.Y,
            decision.Selected,
            decision.TargetCity?.Id,
            decision.TargetCity?.X ?? -1,
            decision.TargetCity?.Y ?? -1,
            decision.TargetArmy?.Id,
            decision.TargetArmy?.X ?? -1,
            decision.TargetArmy?.Y ?? -1,
            city.Score,
            armyScore.Score,
            city.Distance,
            armyScore.Distance,
            city.Skipped + armyScore.Skipped);
        return decision;
    }

    /// <summary>Writes a record from <see cref="DecideUnlogged"/> to the calling thread's log, when one is installed.</summary>
    public static void LogDecision(DecisionRecord record) => _activeLog?.Add(record);

    /// <summary>
    /// The decision over already-computed scorer results. Public so a table-driven test can walk every
    /// branch and boundary without building a state for each. The optional original policy distinguishes
    /// weak <c>&lt;= 100</c> from better-city <c>&gt; 100</c> and selects the original enemy-city continuation;
    /// the default preserves the designed weak checks and resupply-city continuation.
    /// </summary>
    public static Decision DecideFromScores(
        AiWeightsRules rules,
        ArmyState army,
        CityTarget city,
        ArmyTarget armyScore,
        ResupplyCity resupply,
        bool originalWeakBoundary = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(army);

        var moves = army.Moves;
        var supplies = army.SupplyTons;
        var morale = army.Morale;
        var armyScoreValue = armyScore.Score;
        var cityScoreValue = city.Score;
        var cityDist = city.Distance;
        var armyDist = armyScore.Distance;

        var demoralised =
            supplies < rules.DemoralisedSuppliesThreshold
            && morale < rules.DemoralisedMoraleThreshold
            && armyDist > rules.DemoralisedArmyDistanceThreshold;
        var cityIsBetterBuy =
            cityScoreValue > rules.CityScoreThreshold
            && cityDist < moves
            && armyDist > 2 * moves;
        // Research PR75: original F31C uses signed JLE 100 in these two weak
        // branches. The better-city condition above remains strict > 100, and
        // the designed/Improved policy keeps its prior strict weak boundaries.
        var weakArmy = originalWeakBoundary
            ? armyScoreValue <= rules.ArmyScoreThreshold
            : armyScoreValue < rules.ArmyScoreThreshold;
        var weakCity = originalWeakBoundary
            ? cityScoreValue <= rules.CityScoreThreshold
            : cityScoreValue < rules.CityScoreThreshold;

        if (weakArmy || demoralised || cityIsBetterBuy)
        {
            var cityOutOfReach =
                weakCity
                || (supplies < rules.DemoralisedSuppliesThreshold && cityDist > rules.MercenaryRunCityDistanceFar);

            if (cityOutOfReach)
            {
                var wellSupplied = army.TotalTroops / rules.MercenaryRunTroopsDivisor < supplies;
                if (wellSupplied && city.City is not null)
                {
                    var after = Continuation.None;
                    if (armyScoreValue < rules.DefendResupplyArmyScoreThreshold
                        && cityScoreValue > rules.DefendResupplyCityScoreThreshold)
                    {
                        after = originalWeakBoundary ? Continuation.MarchAtCityTarget : Continuation.DefendResupplyCity;
                    }
                    else if (armyScoreValue >= rules.DefendResupplyArmyScoreThreshold)
                    {
                        after = Continuation.ChaseArmy;
                    }

                    return new Decision(Kind.MercenaryRun, city.City, armyScore.Army, resupply, after);
                }

                return new Decision(Kind.MoveToResupplyCity, city.City, armyScore.Army, resupply);
            }

            return new Decision(Kind.AttackCity, city.City, armyScore.Army, resupply);
        }

        return new Decision(Kind.AttackArmy, city.City, armyScore.Army, resupply);
    }

    /// <summary>
    /// The mercenary run's destination (<c>FUN_0044e84c</c>, §3.4): the nearest live pool offer within
    /// <see cref="AiWeightsRules.MercenaryRunOfferRange"/> of the army whose nearest city's owner is not at
    /// war, as that offer's city. <see langword="null"/> when there is none. An offer in a city the army is
    /// already next to is not a destination: the turn-start hire pass takes it from there.
    /// </summary>
    public static CityState? MercenaryRunDestination(AiView view, ArmyState army)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);

        CityState? best = null;
        var bestDistance = int.MaxValue;
        var faithful = ClassicalArmyNavigation.Applies(view);
        var offers = faithful ? view.State.MercenaryPool.OrderBy(s => s.SlotIndex) : view.State.MercenaryPool.AsEnumerable();
        foreach (var slot in offers)
        {
            var distance = AiView.Distance(army.X, army.Y, slot.X, slot.Y);
            if ((faithful ? distance >= view.Ruleset.Ai.MercenaryRunOfferRange : distance > view.Ruleset.Ai.MercenaryRunOfferRange)
                || distance > bestDistance)
            {
                continue;
            }

            CityState? slotCity = null;
            foreach (var city in view.State.Cities)
            {
                if (city.X == slot.X && city.Y == slot.Y)
                {
                    slotCity = city;
                    break;
                }
            }

            if (slotCity is null
                || (!faithful && IsInsideCity(army, slotCity))
                || view.IsAtWar(army.Nation, slotCity.Owner)
                || (distance == bestDistance && (faithful || string.CompareOrdinal(slotCity.Id, best!.Id) >= 0)))
            {
                continue;
            }

            best = slotCity;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>
    /// The original's <c>FUN_0044ebe8</c> — when some own army (the army itself included, on the report's
    /// "some own army" reading) is already within <see cref="AiWeightsRules.GarrisonFallbackCapitalDistance"/>
    /// tiles of the capital, head for the nearest city of any owner; otherwise head for the capital. The
    /// Hazards' "reachable fallback" rule (the user's decision of 2026-10-10 on #925) takes the first
    /// reachable candidate in proximity order (distance ascending, then city id ascending), so a capital
    /// hidden behind an obstacle falls through to the nearer cities in its branch. Returns
    /// <see langword="null"/> when no own capital exists or no candidate is reachable (the layer above
    /// then tries <see cref="EmergencyMoveDestination"/>).
    /// </summary>
    public static (int X, int Y)? GarrisonFallback(
        AiView view,
        ArmyState army,
        GameState state)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);
        ArgumentNullException.ThrowIfNull(state);

        var capital = CapitalCity(view, state, army.Nation);
        if (capital is null)
        {
            return null;
        }

        var someoneAtCapital = false;
        var faithful = ClassicalArmyNavigation.Applies(view);
        foreach (var own in state.Armies)
        {
            var distance = AiView.Distance(own.X, own.Y, capital.X, capital.Y);
            if (string.Equals(own.Nation, army.Nation, StringComparison.Ordinal)
                && (faithful ? distance < view.Ruleset.Ai.GarrisonFallbackCapitalDistance
                    : distance <= view.Ruleset.Ai.GarrisonFallbackCapitalDistance))
            {
                someoneAtCapital = true;
                break;
            }
        }

        if (someoneAtCapital)
        {
            if (faithful)
            {
                CityState? nearest = null;
                var distance = int.MaxValue;
                foreach (var city in state.Cities)
                {
                    var candidate = AiView.Distance(army.X, army.Y, city.X, city.Y);
                    if (candidate >= distance) continue;
                    nearest = city;
                    distance = candidate;
                }
                return nearest is null ? null : (nearest.X, nearest.Y);
            }
            // Near the capital: candidates are every city (not the one the army is inside), nearest first,
            // then city id ascending. The first reachable one is the destination.
            return FirstReachableCity(view, army, state);
        }

        // Otherwise the capital alone is the candidate. If usable, that is the destination.
        if (faithful) return (capital.X, capital.Y);
        var cells = view.World.Terrain.View(view.World.Width, view.World.Height);
        return IsUsableDestination(view, army, capital.X, capital.Y, cells) ? (capital.X, capital.Y) : null;
    }

    /// <summary>
    /// The Hazards' "emergency move" tier (the user's decision of 2026-10-10 on #925): only when the
    /// resupply destination and the garrison-fallback destination are both unreachable. The candidates
    /// are the tiles (other than the army's own tile) the existing move command, ordered to that tile,
    /// reaches exactly this turn within the army's remaining moves (its straight-line walk stops before
    /// none of them, and none is a city, army, fleet or sea tile). The destination is the candidate
    /// nearest the army's nearest own city; an army with no own city uses the nearest city of any owner
    /// instead. Returns <see langword="null"/> when the army is fully boxed in — the layer above logs
    /// <c>"no reachable move"</c> and the army stays put.
    /// </summary>
    public static (int X, int Y)? EmergencyMoveDestination(
        AiView view,
        ArmyState army,
        GameState state)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);
        ArgumentNullException.ThrowIfNull(state);

        if (ClassicalArmyNavigation.Applies(view)) return null;

        var anchor = NearestOwnCityFor(view, army, state) ?? NearestCityOfAnyOwnerFor(view, army, state);
        if (anchor is null)
        {
            // No cities at all: the Hazards' anchor rule cannot pick a destination.
            return null;
        }

        var terrainCells = view.World.Terrain.View(view.World.Width, view.World.Height);
        (int X, int Y)? best = null;
        var bestAnchorDistance = int.MaxValue;
        var bestArmyDistance = int.MaxValue;
        var bestY = int.MaxValue;
        var bestX = int.MaxValue;

        for (var dy = -army.Moves; dy <= army.Moves; dy++)
        {
            for (var dx = -army.Moves; dx <= army.Moves; dx++)
            {
                if (dx == 0 && dy == 0)
                {
                    continue;
                }

                var x = army.X + dx;
                var y = army.Y + dy;
                if (!IsEmergencyReachable(view, army, x, y, terrainCells))
                {
                    continue;
                }

                var anchorDistance = AiView.Distance(x, y, anchor.X, anchor.Y);
                if (anchorDistance > bestAnchorDistance)
                {
                    continue;
                }

                var armyDistance = AiView.Distance(army.X, army.Y, x, y);
                var yValue = y;
                var xValue = x;

                if (anchorDistance < bestAnchorDistance
                    || (anchorDistance == bestAnchorDistance && armyDistance < bestArmyDistance)
                    || (anchorDistance == bestAnchorDistance && armyDistance == bestArmyDistance && (yValue < bestY
                        || (yValue == bestY && xValue < bestX))))
                {
                    best = (x, y);
                    bestAnchorDistance = anchorDistance;
                    bestArmyDistance = armyDistance;
                    bestY = yValue;
                    bestX = xValue;
                }
            }
        }

        return best;
    }

    /// <summary>Prepare the original first aim and final goal; Improved retains its single walk.</summary>
    public static MoveArmyCommand? MarchCommand(AiView view, ArmyState army, GridPoint target, GridPoint? initialAim = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);
        if (!ClassicalArmyNavigation.Applies(view))
        {
            var legacyAim = initialAim ?? target;
            return new(view.NationId, army.Id, legacyAim.X, legacyAim.Y);
        }
        bool Valid(GridPoint point) => (uint)point.X < (uint)view.World.Width
            && (uint)point.Y < (uint)view.World.Height && view.IsArmyPassable(point);
        // The final target may be a carried enemy on sea; the command's first aim is the land tile
        // validated by MoveArmyCommandHandler before its ferry handoff. Do not reject that raw goal.
        if ((uint)target.X >= (uint)view.World.Width || (uint)target.Y >= (uint)view.World.Height) return null;
        var aim = initialAim ?? target;
        var origin = new GridPoint(army.X, army.Y);
        if (initialAim is null && !army.IsEmbarked && origin != target
            && ClassicalArmyNavigation.Classify(origin.X, origin.Y) == ClassicalArmyNavigation.Classify(target.X, target.Y))
        {
            try
            {
                if (!ClassicalArmyNavigation.DirectLine(view, origin, target))
                {
                    // A failed DB38 is an executed no-op, not an absent E84C command: its immediate
                    // same-army garrison walk can inherit suppression (#1749). The handler validates
                    // the failed search and reports that transient result to the AI dispatcher.
                    if (ClassicalArmyNavigation.Intermediate(view, origin, target).Point is { } point) aim = point;
                }
            }
            catch (NotSupportedException) { return null; } // Keep undefined original graph/stack contexts bounded.
        }
        return Valid(aim) ? new(view.NationId, army.Id, aim.X, aim.Y, MoveWalkPolicy.AiContinuation, target.X, target.Y) : null;
    }

    /// <summary>The first city a Bresenham walk from <paramref name="army"/> can reach, in distance-then-id order.</summary>
    private static (int X, int Y)? FirstReachableCity(
        AiView view,
        ArmyState army,
        GameState state)
    {
        (int X, int Y)? best = null;
        var bestDistance = int.MaxValue;
        string? bestId = null;
        var terrainCells = view.World.Terrain.View(view.World.Width, view.World.Height);

        foreach (var city in state.Cities)
        {
            if (IsInsideCity(army, city))
            {
                continue;
            }

            var distance = AiView.Distance(army.X, army.Y, city.X, city.Y);
            if (!IsUsableDestination(view, army, city.X, city.Y, terrainCells))
            {
                continue;
            }

            if (best is null
                || distance < bestDistance
                || (distance == bestDistance && string.CompareOrdinal(city.Id, bestId!) < 0))
            {
                best = (city.X, city.Y);
                bestDistance = distance;
                bestId = city.Id;
            }
        }

        return best;
    }

    private static CityState? NearestOwnCityFor(AiView view, ArmyState army, GameState state)
    {
        CityState? best = null;
        var bestDistance = int.MaxValue;
        foreach (var city in state.Cities)
        {
            if (!string.Equals(city.Owner, army.Nation, StringComparison.Ordinal))
            {
                continue;
            }

            var d = AiView.Distance(army.X, army.Y, city.X, city.Y);
            if (d < bestDistance || (d == bestDistance && string.CompareOrdinal(city.Id, best!.Id) < 0))
            {
                best = city;
                bestDistance = d;
            }
        }

        return best;
    }

    private static CityState? NearestCityOfAnyOwnerFor(AiView view, ArmyState army, GameState state)
    {
        CityState? best = null;
        var bestDistance = int.MaxValue;
        foreach (var city in state.Cities)
        {
            if (IsInsideCity(army, city))
            {
                continue;
            }

            var d = AiView.Distance(army.X, army.Y, city.X, city.Y);
            if (d < bestDistance || (d == bestDistance && string.CompareOrdinal(city.Id, best!.Id) < 0))
            {
                best = city;
                bestDistance = d;
            }
        }

        return best;
    }

    /// <summary>
    /// True when the existing move command, ordered to (<paramref name="x"/>, <paramref name="y"/>),
    /// reaches exactly that tile this turn: the very <see cref="MovementWalker"/> the command runs,
    /// priced by the ruleset's terrain table (forest 2, mountains and rivers 4 in the shipped rulesets),
    /// ends on the tile, so the cost of every step is paid from the army's remaining moves and the
    /// walk is stopped by no sea tile, city, army or fleet. The count of steps decides nothing: a
    /// three-step path across a mountain costs more than the army has. Used by
    /// <see cref="EmergencyMoveDestination"/> to pick an attainable distinct tile.
    /// </summary>
    private static bool IsEmergencyReachable(AiView view, ArmyState army, int x, int y, System.Collections.Immutable.ImmutableArray<int> terrainCells)
    {
        var walk = WalkTowards(view, army, x, y, terrainCells);
        return walk is not null
            && walk.StopReason == MovementStopReason.ReachedDestination
            && walk.FinalPosition.X == x
            && walk.FinalPosition.Y == y;
    }

    /// <summary>
    /// A resupply or garrison destination the AI may march at: the reachability rule does not skip it
    /// (<see cref="IsReachable"/>) <em>and</em> the existing move command makes progress toward it this
    /// turn, which the real <see cref="MovementWalker"/>, priced by the ruleset's terrain table, decides
    /// (the user's decision of 2026-10-10 on #925, after the final review's R1). A first step dearer than
    /// the army's remaining moves (a forest, a mountain, a river) would make the handler abort the
    /// order and zero the army's moves with the army still on its tile; such a destination is passed
    /// over so the chain continues with the next candidate and then the emergency move. The mover itself
    /// is unchanged.
    /// </summary>
    /// <summary>
    /// Whether a march toward (<paramref name="x"/>, <paramref name="y"/>) enters at least one tile this
    /// turn, priced by the real walker and the ruleset's terrain costs. Every march the military phase
    /// proposes is checked with it (Sol's R1 on PR #933: an attack march whose first step costs more than
    /// the army's remaining moves was accepted and parked the army with its moves zeroed), so a march
    /// that cannot progress is never proposed and the fallback chain takes over. The mover is unchanged.
    /// </summary>
    internal static bool MarchMakesProgress(AiView view, ArmyState army, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(army);
        var terrainCells = view.World.Terrain.View(view.World.Width, view.World.Height);
        return WalkTowards(view, army, x, y, terrainCells) is { Moved: true };
    }

    private static bool IsUsableDestination(AiView view, ArmyState army, int x, int y, System.Collections.Immutable.ImmutableArray<int> terrainCells) =>
        IsReachable(view, army, x, y)
        && WalkTowards(view, army, x, y, terrainCells) is { Moved: true };

    /// <summary>
    /// The movement walker run from the army toward (<paramref name="x"/>, <paramref name="y"/>) with
    /// the army's remaining moves, the ruleset's terrain costs and every city, army, fleet and impassable
    /// tile as a blocker; <see langword="null"/> for a destination off the map.
    /// </summary>
    private static MovementWalkResult? WalkTowards(AiView view, ArmyState army, int x, int y, System.Collections.Immutable.ImmutableArray<int> terrainCells, int? moves = null)
    {
        var world = view.World;
        if ((uint)x >= (uint)world.Width || (uint)y >= (uint)world.Height)
        {
            return null;
        }

        string? TileTypeIdAt(GridPoint point) =>
            (uint)point.X < (uint)world.Width && (uint)point.Y < (uint)world.Height
                ? world.TileTypeByCode(terrainCells[(point.Y * world.Width) + point.X])?.Id
                : null;

        bool IsBlocked(GridPoint point)
        {
            if (!view.IsArmyPassable(point))
            {
                return true;
            }

            foreach (var city in view.State.Cities)
            {
                if (city.X == point.X && city.Y == point.Y)
                {
                    return true;
                }
            }

            foreach (var other in view.State.Armies)
            {
                if (!string.Equals(other.Id, army.Id, StringComparison.Ordinal)
                    && other.X == point.X && other.Y == point.Y)
                {
                    return true;
                }
            }

            foreach (var fleet in view.State.Fleets)
            {
                if (!fleet.IsUnderConstruction && fleet.X == point.X && fleet.Y == point.Y)
                {
                    return true;
                }
            }

            return false;
        }

        return MovementWalker.Walk(
            new GridPoint(army.X, army.Y),
            new GridPoint(x, y),
            moves ?? army.Moves,
            view.Ruleset.Terrain,
            TileTypeIdAt,
            IsBlocked,
            NullEventSink.Instance,
            step: view.Ruleset.Flags.StrategicStep,
            worldSize: new GridPoint(world.Width, world.Height));
    }

    /// <summary>
    /// <c>[designed]</c> reachability rule (the user's decision of 2026-10-10 on #925, the same idea as
    /// #907's fix): a target is reachable when the real walker, given an unlimited budget, either reaches it
    /// or stops right beside it (its tile holds the city or army the attack command then takes over). Since
    /// #1012 the walker steps around a city, army or fleet on the line through a lateral alternative, as the
    /// original does, so only a line with no open way past an obstacle (sea, or blockers on every side)
    /// skips the target and the tree takes its next-best.
    /// </summary>
    public static bool IsReachable(AiView view, ArmyState army, int targetX, int targetY)
    {
        var walk = WalkTowards(view, army, targetX, targetY, view.TerrainCells, UnlimitedMoves);
        var target = new GridPoint(targetX, targetY);
        return walk is not null
            && (walk.StopReason == MovementStopReason.ReachedDestination
                || (walk.StopReason == MovementStopReason.BlockedByMarker && walk.BlockedAt == target
                    && AiView.Distance(walk.FinalPosition.X, walk.FinalPosition.Y, targetX, targetY) <= 1));
    }

    /// <summary>A budget no walk across the map can spend: reachability ignores this turn's moves.</summary>
    private const int UnlimitedMoves = 1_000_000;

    /// <summary>
    /// True when the army is "in" <paramref name="city"/> for the destination scorers. The original's
    /// armies stand on a city's tile (distance 0) and the resupply and fallback scorers skip that city;
    /// the clone's walker never lets an army onto a city tile (<c>MoveArmyCommandHandler.IsBlocked</c>),
    /// so the nearest an army can get is the adjacent tile, and a march at an adjacent city has no
    /// first step. The adjacent tile is therefore the clone's "arrived", and that city is skipped too.
    /// </summary>
    private static bool IsInsideCity(ArmyState army, CityState city) =>
        AiView.Distance(army.X, army.Y, city.X, city.Y) <= 1;

    /// <summary>Own-capital lookup that never throws when a nation's capital pointer is stale.</summary>
    private static CityState? CapitalCity(AiView view, GameState state, string nationId)
    {
        var nation = state.NationById(nationId);
        if (nation is null || nation.CapitalCityId is null)
        {
            return null;
        }

        return state.CityById(nation.CapitalCityId);
    }

    /// <summary>
    /// The region id for a coordinate: the region of the nearest city that
    /// <see cref="AiWeightsRules.CityRegionById"/> assigns one to (the first listed wins a tie). An empty
    /// list means every coordinate sits in region <c>0</c>, the shipped-world behaviour.
    /// </summary>
    private static int RegionOf(AiView view, int x, int y)
    {
        var region = 0;
        var nearest = int.MaxValue;
        foreach (var assignment in view.Ruleset.Ai.CityRegionById)
        {
            var city = view.State.CityById(assignment.CityId);
            if (city is null)
            {
                continue;
            }

            var distance = AiView.Distance(x, y, city.X, city.Y);
            if (distance < nearest)
            {
                nearest = distance;
                region = assignment.Region;
            }
        }

        return region;
    }

    /// <summary>Own-capital predicate, delegated to <see cref="CapitalOwnership.IsAnyNationsCapital"/>.</summary>
    private static CityOrderRule? FortifyOrder(Ruleset ruleset)
    {
        if (BattleCommandRuleset.FortificationOrderIdIn(ruleset) is not { } orderId)
        {
            return null;
        }

        foreach (var order in ruleset.CityOrders.Orders)
        {
            if (string.Equals(order.Id, orderId, StringComparison.Ordinal))
            {
                return order;
            }
        }

        return null;
    }
}
