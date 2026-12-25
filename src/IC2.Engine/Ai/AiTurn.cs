using IC2.Engine.Battle.Commands;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Economy;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Movement.Commands;
using static IC2.Engine.Ai.AiFormat;

namespace IC2.Engine.Ai;

/// <summary>Instrumentation of an accepted original march, including swing/stay-put results.</summary>
[DomainEvent("ai.original-march-dispatched")]
public sealed record OriginalArmyMarchDispatched(string ArmyId, string NationId, int FromX, int FromY,
    int AimX, int AimY, int TargetX, int TargetY) : DomainEvent;

/// <summary>Everything one AI seat's turn did, for the caller and for the per-seed log.</summary>
/// <param name="State">The state after the turn.</param>
/// <param name="NationId">The seat that acted.</param>
/// <param name="Log">One line per decision, in the order they were made.</param>
/// <param name="CommandsIssued">How many commands were dispatched.</param>
/// <param name="CommandsRejected">
/// How many of them came back refused. <strong>This must be zero</strong>
/// (<c>docs/task-catalogue.md</c> T22 Done-when 1); the soak asserts it across all fifty seeds. It is
/// counted rather than thrown on so that a failing seed's log shows which command and why, instead of an
/// exception with no context.
/// </param>
/// <param name="ProjectionMismatches">
/// How many times a declare-war-then-attack pair had its attack refused <em>by the probe</em> after the
/// declaration actually landed, although the projection said it would be legal. Also required to be zero.
/// See <see cref="AiTurn"/>'s remarks.
/// </param>
/// <param name="HitActionCap">Whether the turn stopped because it reached <see cref="AiWeightsRules.MaxActionsPerTurn"/>.</param>
public sealed record AiTurnOutcome(
    GameState State,
    string NationId,
    IReadOnlyList<string> Log,
    int CommandsIssued,
    int CommandsRejected,
    int ProjectionMismatches,
    bool HitActionCap);

/// <summary>
/// One AI seat's turn: the interleaved army resupply-and-hire step, the fleet resupply, then a greedy loop
/// of scored candidates. Classical Faithful finishes each own army in table order; Improved compares
/// candidates across armies. Non-army phase placement is unchanged.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Greedy and one step deep, deliberately.</strong> <c>docs/game-design.md</c> §AI asks for "<em>a
/// heuristic scoring function per candidate action, pick the highest score, no search/lookahead</em>",
/// and says why: it is easy to reason about, easy to tune from data, and easy to unit-test. The loop
/// re-generates candidates after every action instead of executing a pre-built plan, because a plan built
/// against the state at the start of the turn would be stale the moment its first command landed — an
/// army that has attacked has no moves, a nation that has recruited has less treasury — and a stale plan
/// is precisely how a command gets refused.
/// </para>
/// <para>
/// <strong>Ties are broken by the seat's own random stream.</strong> <c>docs/game-design.md</c>
/// §"Testing and determinism" names "AI tie-breaking" as one of the three places randomness belongs, so
/// candidates that score <em>exactly</em> equal are separated by <see cref="IRng.NextInt(int)"/> rather
/// than by list position. Only exact ties: a one-point difference in score decides itself, so a
/// behaviour a test pins never depends on a draw.
/// </para>
/// <para>
/// <strong>Only the two unconditional up-front passes edit the state directly.</strong> Every decision
/// goes out as a command through <see cref="ICommandDispatch"/>, which is the seam
/// <see cref="SystemContext.Commands"/> exists for: "<em>an AI that wrote to the state directly would
/// skip every legality check a human seat's order goes through, and would leave no command log for a
/// replay to follow</em>". The two exceptions are both T38's automatic resupply and T76's mercenary hire,
/// which are pure functions with no command of their own: <see cref="AiMercenaryHirePass"/> reproduces
/// the original's single <c>FUN_0044E41C</c> step — each army's resupply and hire interleaved city by
/// city — and <see cref="AiResupplyPass"/> runs the fleet half of automatic resupply. Both are
/// unconditional within their gates rather than scored decisions, and inventing commands for them would
/// be new command types outside those tasks' Owns lists.
/// </para>
/// <para>
/// <strong>The declare-then-attack pair is verified twice.</strong>
/// <see cref="AiMilitaryPhase"/> gates it against the state
/// <see cref="Diplomacy.RelationTransitions.DeclareWar"/> projects; this loop re-runs
/// <see cref="AttackLegality.Check(GameState, Ruleset, AttackArmyCommand)"/> against the state the real
/// declaration produced, and abandons the attack rather than sending one that would be refused. On a
/// correct engine the two always agree and <see cref="AiTurnOutcome.ProjectionMismatches"/> stays zero;
/// the counter exists so that if they ever stop agreeing, the soak says so instead of the AI quietly
/// collecting rejections.
/// </para>
/// </remarks>
public static partial class AiTurn
{
    /// <summary>Plays one AI seat's turn.</summary>
    /// <param name="state">The state at the start of the seat's orders phase.</param>
    /// <param name="ruleset">The loaded ruleset.</param>
    /// <param name="world">The loaded world.</param>
    /// <param name="commands">The dispatcher every decision goes through.</param>
    /// <param name="rng">This seat's own stream for this turn.</param>
    /// <param name="events">Where accepted commands' events are published.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public static AiTurnOutcome Run(
        GameState state,
        Ruleset ruleset,
        World world,
        ICommandDispatch commands,
        IRng rng,
        IEventSink events)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ruleset);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentNullException.ThrowIfNull(events);

        var nationId = state.ActiveNationId;
        var log = new List<string>();

        var nation = state.NationById(nationId);
        if (nation is null || nation.Eliminated || nation.Control != SeatControl.Ai)
        {
            // Not this system's seat. Recorded rather than silently skipped so a log with no decisions
            // in it says which reason applied.
            log.Add(Inv(
                "skipped: seat '{0}' is {1}", nationId,
                nation is null ? "not a known nation" : nation.Eliminated ? "eliminated" : "not AI-controlled"));
            return new AiTurnOutcome(state, nationId, log, 0, 0, 0, HitActionCap: false);
        }

        if (nation.IsBarbarian)
            return RunBarbarian(state, ruleset, world, commands, rng, events, nation);

        if (nation.Unity <= 0)
        {
            // The original's PlayComputerTurn wraps the whole computer turn in Unity > 0 (issue #2221).
            // The barbarian branch above is a modern addition driven by BarbarianArrivalSystem and is
            // kept independent of Unity; ordinary AI seats at or below zero unity issue no orders, while
            // the seat still rotates outside this system.
            log.Add(Inv("skipped: seat '{0}' is at zero unity", nationId));
            return new AiTurnOutcome(state, nationId, log, 0, 0, 0, HitActionCap: false);
        }

        var personality = AiPersonalityProfile.For(nation, ruleset);
        log.Add(Inv(
            "seat {0}: aggression {1}, expansionDrive {2}, loyaltyToAlliances {3} (permille)",
            nationId,
            personality.AggressionPermille,
            personality.ExpansionDrivePermille,
            personality.LoyaltyToAlliancesPermille));

        var issued = 0;
        var rejected = 0;
        var mismatches = 0;
        var fleetRoutes = new OriginalFleetRoutes();
        events = fleetRoutes.Capture(events); // Accepted army requests live only inside this seat invocation.
        var originalDiplomacy = ruleset.Flags.AiEconomy == AiEconomyModel.Original;
        var originalFleets = ClassicalFleetNavigation.Applies(new AiView(state, ruleset, world, nationId));

        // FA20 runs own diplomacy before FFBC, so a same-seat war is already
        // visible to mobilisation, capital defence and support (#1771).
        if (originalDiplomacy)
        {
            var diplomacy = RunFaithfulDiplomacy(state, ruleset, world, commands, events, rng, nationId, log);
            state = diplomacy.State; issued += diplomacy.Issued;
            rejected += diplomacy.Rejected;
            mismatches += diplomacy.Mismatches;
        }

        // T157 (#926): the original's economy phase runs once, before everything the army and fleet
        // phases do (FUN_0044fa20's order), so it reads the treasury and armies as the turn starts, ahead of the
        // resupply and mercenary passes below. Under the designed economy this is skipped and AiEconomyPhase proposes as before.
        if (ruleset.Flags.AiEconomy == AiEconomyModel.Original)
        {
            var economy = AiFaithfulEconomy.Run(state, ruleset, world, commands, events, rng, nationId, log);
            state = economy.State;
            issued += economy.Issued;
            rejected += economy.Rejected;
        }

        // T245: F31C calls capital defence before the per-army E41C support/hire and target loop.
        // Run once here, outside the regenerated candidate loop, with the live table order.
        var defence = AiCapitalDefence.Run(state, ruleset, world, nationId, commands, events, log);
        state = defence.State;
        issued += defence.Issued;
        rejected += defence.Rejected;
        if (commands is IAiBattleInterruption { ArmyPhaseInterrupted: true })
        {
            log.Add("army phase interrupted before support; retaining the fleet pass");
            var interruptedFleets = OriginalFleetPhase.Run(state, ruleset, world, nationId, fleetRoutes, commands, events, rng, log);
            return new(interruptedFleets.State, nationId, log, issued + interruptedFleets.Issued,
                rejected + interruptedFleets.Rejected, 0, false);
        }
        // F31C loads the physical count at 44F32F, after EFC8 at 44F32A (#1660).
        var armyOrder = ClassicalArmyNavigation.Applies(new AiView(state, ruleset, world, nationId))
            ? new OriginalArmyOrder(Armies.ArmyTable.Slots(state).Count) : null;

        // R1: the original's FUN_0044E41C is one loop per army over the cities, and each in-range city
        // iteration resupplies the army (FUN_0044f6d8) before hiring at that city. AiMercenaryHirePass.Run
        // reproduces that loop, so the hire at an earlier city raises the troop count a later city's
        // resupply sees. The pass captures each army's entry purse itself, before that army's own first
        // resupply, so it already gates the hire on the pre-resupply purse here; the snapshot below only
        // matters to a caller that resupplies the army before calling the pass, and is kept because that
        // caller exists (AiMercenaryHirePassTests.The_money_gate_reads_the_entry_purse_not_the_post_resupply_one).
        var moneyAtTurnStart = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var army in state.Armies)
        {
            moneyAtTurnStart[army.Id] = army.Money;
        }

        var mercenary = armyOrder is not null ? new AiMercenaryHirePass.Result(state, 0, 0)
            : AiMercenaryHirePass.Run(state, ruleset, nationId, moneyAtTurnStart);
        state = mercenary.State;

        // The hire pass already ran every army's resupply, interleaved city by city. Only the fleet half
        // of AiResupplyPass is left, so slice the armies out and let its own army loop do nothing. Its
        // cities, fleets and nations are this state's own, so merge those fields back and keep the armies
        // the hire pass produced.
        var fleetResupply = originalFleets ? new AiResupplyPass.Result(state, 0, 0, 0, 0)
            : AiResupplyPass.Run(state with { Armies = ValueList<ArmyState>.Empty }, ruleset, nationId);
        state = state with
        {
            Cities = fleetResupply.State.Cities,
            Fleets = fleetResupply.State.Fleets,
            Nations = fleetResupply.State.Nations,
        };

        // One resupply line, the same shape AiResupplyPass reported before T76, now summing the army half
        // done inside the hire pass and the fleet half done here.
        void LogSupport()
        {
            log.Add(Inv(
                "resupply: {0} army transfers, {1} fleet transfers, {2} tons, {3} talents",
                mercenary.ArmyTransfers,
                fleetResupply.FleetTransfers,
                mercenary.TonsMoved + fleetResupply.TonsMoved,
                mercenary.TalentsPaid + fleetResupply.TalentsPaid));
            log.Add(mercenary.Describe());
        }
        if (armyOrder is null) LogSupport();
        AiView PrepareArmy(AiView current, ArmyState army)
        {
            var next = AiMercenaryHirePass.RunArmy(current.State, ruleset, nationId, army.Id);
            mercenary = new(next.State, mercenary.OffersHired + next.OffersHired,
                mercenary.ArmiesHired + next.ArmiesHired, mercenary.ArmyTransfers + next.ArmyTransfers,
                mercenary.TonsMoved + next.TonsMoved, mercenary.TalentsPaid + next.TalentsPaid);
            return new(next.State, ruleset, world, nationId);
        }

        var hitCap = true;
        var marched = new List<string>();

        // T60 Done-when 1: one siege-gate sample per turn, taken on the first proposal pass only. Later
        // passes see the same standing adjacencies again, so feeding them in too would count situations
        // once per action rather than once per turn. See AiSiegeGateTally.
        var siegeGates = new AiSiegeGateTally();

        // Hazards step 4 (#925): an army boxed in (moves left, no reachable resupply, garrison or
        // emergency tile) stays put, and the log says so once per army per turn, whichever path found it.
        var boxedInLogged = new HashSet<string>(StringComparer.Ordinal);

        for (var action = 0; action < ruleset.Ai.MaxActionsPerTurn; action++)
        {
            var view = new AiView(state, ruleset, world, nationId);
            var candidates = new List<AiCandidate>();
            var boxedIn = new List<string>();
            if (armyOrder is null)
                AiMilitaryPhase.Propose(view, personality, rng, marched, candidates, action == 0 ? siegeGates : null, boxedIn, includeOwnWar: !originalDiplomacy);
            else
            {
                view = AiMilitaryPhase.ProposeInOriginalArmyOrder(view, personality, rng, marched, candidates,
                    siegeGates, boxedIn, armyOrder, PrepareArmy, includeOwnWar: !originalDiplomacy);
                state = view.State;
            }
            foreach (var boxedArmyId in boxedIn)
            {
                if (boxedInLogged.Add(boxedArmyId))
                {
                    log.Add(Inv("no reachable move for {0}: army stays put", boxedArmyId));
                }
            }

            // Faithful mobilisation already ran in slot order before recruitment, with its initial
            // queue latch and deficit. A later scored pass would bypass that per-turn stop.
            if (ruleset.Flags.AiEconomy != AiEconomyModel.Original)
            {
                AiEconomyPhase.Propose(view, personality, candidates);
            }
            if (!originalDiplomacy)
                AiDiplomacyPhase.Propose(view, personality, rng, candidates);

            var chosen = Select(candidates, rng, ruleset);
            if (chosen is null)
            {
                log.Add(Inv("no candidate scored at least {0}; turn ends", ruleset.Ai.MinimumActionScore));
                hitCap = false;
                break;
            }

            log.Add(Inv(
                "chose [{0}/{1}] score {2} of {3} candidates -- {4}",
                chosen.Phase, chosen.Kind, chosen.Score, candidates.Count, chosen.Rationale));

            if (chosen.IsMarch && chosen.SubjectId is { } marchingArmyId)
            {
                marched.Add(marchingArmyId);
            }

            var before = state;
            var subjectId = chosen.SubjectId;
            var beforeArmy = subjectId is { } sid ? state.ArmyById(sid) : null;
            var execution = Execute(state, ruleset, world, commands, events, chosen, log);
            var inheritFailedIntermediate = chosen.OriginalMercenaryRun && execution.FailedIntermediateSearch;
            state = execution.State;
            armyOrder?.Dispatched(subjectId);
            var changed = !AiSubstantiveState.AreEquivalent(before, state);
            if (changed)
            {
                // CommandsIssued counts only what actually moved the state. An accepted command that left
                // every substantive field untouched -- the "no-op" case a blocked march falls into, for
                // instance -- does not belong on the same axis as one that took effect: a soak's stall
                // counter increments only when CommandsIssued == 0, so counting a no-op there hides a
                // true stall from the metric that exists to find it. Rejected commands are tracked on
                // their own counter; they never count here.
                issued += execution.Issued;
            }

            rejected += execution.Rejected;
            mismatches += execution.Mismatches;
            if (commands is IAiBattleInterruption { ArmyPhaseInterrupted: true })
            {
                log.Add("army phase interrupted; retaining the fleet pass");
                hitCap = false;
                break;
            }

            if (execution.Rejected == 0 && chosen.OriginalMercenaryContinuation is { } continuation
                && subjectId is { } continuingArmyId)
            {
                // F31C's own continuation is a different frame, outside the measured E84C/EBE8 carry.
                inheritFailedIntermediate = false;
                var beforeContinuation = state;
                var followup = RunMercenaryContinuation(state, ruleset, world, nationId, continuingArmyId,
                    continuation, chosen.OriginalMercenaryContinuationEndCheck, commands, events, log);
                state = followup.State;
                if (!AiSubstantiveState.AreEquivalent(beforeContinuation, state)) issued += followup.Issued;
                rejected += followup.Rejected;
                mismatches += followup.Mismatches;
                execution = execution with { State = state, Rejected = execution.Rejected + followup.Rejected };
            }
            if (commands is IAiBattleInterruption { ArmyPhaseInterrupted: true })
            {
                log.Add("army phase interrupted after mercenary continuation; retaining the fleet pass");
                hitCap = false;
                break;
            }

            // #1723, research dbe3616: faithful F31C calls FUN_0044AAB4 after
            // execution, and falls back only at the recomputed full allowance.
            // An out-and-back swing (or earlier spending) has acted even though
            // its tile is unchanged. Keep T156's tile policy for designed worlds;
            // rejected/deleted/zero-move guards and command counters stay intact.
            if (execution.Issued > 0
                && execution.Rejected == 0
                && beforeArmy is { } beforeTile
                && subjectId is { } armyId
                && state.ArmyById(armyId) is { } afterTile
                && afterTile.Moves > 0
                && (ClassicalArmyNavigation.Applies(view)
                    ? afterTile.Moves == SupplyMoraleRule.MovesForActionCheck(afterTile, ruleset)
                    : beforeTile.X == afterTile.X && beforeTile.Y == afterTile.Y))
            {
                RunGarrisonFallback(view, armyId, ruleset, commands, events, ref state, log,
                    ref issued, ref rejected, ref mismatches, marched, boxedInLogged, inheritFailedIntermediate);
            }

            if (AiSubstantiveState.AreEquivalent(before, state))
            {
                // Original swing/stay-put is a valid march result. This army is already in marched,
                // so it cannot repeat that march; continue with the other armies instead of letting
                // the designed no-op guard end their seat as well. Other no-op policies are unchanged.
                if (ClassicalArmyNavigation.Applies(view) && chosen.IsMarch && beforeArmy is not null
                    && execution.Rejected == 0)
                {
                    log.Add("original march changed nothing substantive; continue with other armies");
                    continue;
                }
                // The command (and any fallback after it) was accepted and changed nothing the game can
                // act on -- a blocked march, for instance. Re-proposing it would produce the same
                // non-event, so the turn stops here rather than burning the action cap on it.
                log.Add("last action changed nothing substantive; turn ends");
                hitCap = false;
                break;
            }
        }

        if (armyOrder is not null) LogSupport();
        if (originalFleets)
        {
            var fleets = OriginalFleetPhase.Run(state, ruleset, world, nationId, fleetRoutes, commands, events, rng, log);
            state = fleets.State;
            issued += fleets.Issued;
            rejected += fleets.Rejected;
        }

        if (hitCap)
        {
            log.Add(Inv("action cap {0} reached", ruleset.Ai.MaxActionsPerTurn));
        }

        if (siegeGates.Describe() is { } gates)
        {
            log.Add(gates);
        }

        return new AiTurnOutcome(state, nationId, log, issued, rejected, mismatches, hitCap);
    }

    /// <summary>
    /// The highest-scoring candidate at or above <see cref="Model.AiWeightsRules.MinimumActionScore"/>,
    /// with exact ties broken by one draw from the seat's stream.
    /// </summary>
    /// <remarks>
    /// The tied set is collected in candidate order — that is, in the order the three phases proposed
    /// them, which is itself fixed by <see cref="GameState"/>'s own list orders — so the index the draw
    /// picks means the same thing on every run. A single-element tie takes no draw at all, so the number
    /// of draws a turn makes depends only on how many exact ties it saw.
    /// </remarks>
    private static ExecutionResult RunFaithfulDiplomacy(GameState state, Ruleset ruleset, World world,
        ICommandDispatch commands, IEventSink events, IRng rng, string nationId, List<string> log)
    {
        var leaders = AiOwnDiplomacyRule.WarTargetLeaders(state, ruleset, world, nationId).ToHashSet(StringComparer.Ordinal);
        var swaps = new OriginalTradeSwapPass();
        var issued = 0;
        var rejected = 0;
        var mismatches = 0;
        // Direct trades consume partner capacity; the closing swap cursor advances
        // monotonically through the nation table. Never repeat this phase after armies.
        while (true)
        {
            var view = new AiView(state, ruleset, world, nationId);
            var candidates = new List<AiCandidate>();
            AiMilitaryPhase.ProposeOwnWarDeclaration(view, rng, candidates);
            AiDiplomacyPhase.Propose(view, AiPersonalityProfile.For(view.Nation, ruleset), rng, candidates,
                includeTradeSwaps: false, firstSweepWarLeaders: leaders);
            swaps.Propose(view, candidates);
            var chosen = Select(candidates, rng, ruleset);
            if (chosen is null) break;
            log.Add(Inv("chose [{0}/{1}] score {2} of {3} candidates -- {4}",
                chosen.Phase, chosen.Kind, chosen.Score, candidates.Count, chosen.Rationale));
            var before = state;
            var execution = Execute(state, ruleset, world, commands, events, chosen, log);
            state = execution.State;
            rejected += execution.Rejected; mismatches += execution.Mismatches;
            if (chosen.Kind == "ai-swap-trade-partner") swaps.Dispatched(execution.Rejected > 0);
            if (!AiSubstantiveState.AreEquivalent(before, state)) issued += execution.Issued;
            else break;
            if (execution.Rejected > 0 || execution.Mismatches > 0) break;
        }
        return new(state, issued, rejected, mismatches);
    }

    private static AiCandidate? Select(List<AiCandidate> candidates, IRng rng, Ruleset ruleset)
    {
        var bestScore = long.MinValue;
        foreach (var candidate in candidates)
        {
            if (candidate.Score >= ruleset.Ai.MinimumActionScore && candidate.Score > bestScore)
            {
                bestScore = candidate.Score;
            }
        }

        if (bestScore == long.MinValue)
        {
            return null;
        }

        var tied = new List<AiCandidate>();
        foreach (var candidate in candidates)
        {
            if (candidate.Score == bestScore)
            {
                tied.Add(candidate);
            }
        }

        return tied.Count == 1 ? tied[0] : tied[rng.NextInt(tied.Count)];
    }

    private readonly record struct ExecutionResult(GameState State, int Issued, int Rejected, int Mismatches,
        bool FailedIntermediateSearch = false);

    private static ExecutionResult RunMercenaryContinuation(GameState state, Ruleset ruleset, World world,
        string nationId, string armyId, GridPoint target, OriginalWalkEndCheck endCheck,
        ICommandDispatch commands, IEventSink events, List<string> log)
    {
        if (state.ArmyById(armyId) is not { } army) return new(state, 0, 0, 0);
        var view = new AiView(state, ruleset, world, nationId);
        if (army.Moves <= 0)
        {
            if (OriginalArmyTransport.ZeroMoveRendezvous(view, army, target) is { } request)
            {
                events.Publish(new OriginalArmyTransportAttempted(armyId, nationId, army.X, army.Y,
                    target.X, target.Y, request.FleetId));
                events.Publish(request);
                log.Add(Inv("original zero-move mercenary rendezvous {0}: fleet {1} toward ({2}, {3})",
                    armyId, request.FleetId, request.X, request.Y));
            }
            return new(state, 0, 0, 0);
        }
        if (AiArmyTargetTree.MarchCommand(view, army, target) is not { } command)
        {
            log.Add("original mercenary continuation: no supported march");
            return new(state, 0, 0, 0);
        }
        log.Add(Inv("original mercenary continuation {0} toward ({1}, {2})", armyId, target.X, target.Y));
        return Execute(state, ruleset, world, commands, events,
            AiCandidate.Single(AiPhase.Military, AiCandidate.ApproachKind, command with { EndCheck = endCheck }, ruleset.Ai.MinimumActionScore,
                "original E84C continuation", armyId), log);
    }

    /// <summary>
    /// T156 (issue #925) Done-when 3: the original's garrison fallback
    /// (<c>FUN_0044ebe8</c>). The caller gates Faithful by AAB4's full move allowance
    /// (#1723); designed/custom navigation retains T156's unchanged-tile gate. If
    /// some own army (the army itself included, on the
    /// report's "if *some own army*" reading) is already within
    /// <see cref="AiWeightsRules.GarrisonFallbackCapitalDistance"/> tiles of the capital, head for the
    /// nearest city of any owner; otherwise head for the capital. The fallback is one more command
    /// (<c>MoveArmyCommand</c>), so its accepted/rejected path feeds the same counters as any other
    /// command this loop processed.
    /// </summary>
    private static void RunGarrisonFallback(
        AiView view,
        string armyId,
        Ruleset ruleset,
        ICommandDispatch commands,
        IEventSink events,
        ref GameState state,
        List<string> log,
        ref int issued,
        ref int rejected,
        ref int mismatches,
        List<string> marched,
        HashSet<string> boxedInLogged,
        bool inheritFailedIntermediate = false)
    {
        view = new AiView(state, ruleset, view.World, view.NationId);
        var army = state.ArmyById(armyId)!;
        var faithful = ClassicalArmyNavigation.Applies(view);
        (int X, int Y)? dest = AiArmyTargetTree.GarrisonFallback(view, army, state);
        string? tierLabel = null;
        if (dest is null && !faithful)
        {
            // Hazards' "fallback is reachable too": when no garrison candidate is reachable, try the
            // emergency move (the tile the existing move command can reach this turn).
            dest = AiArmyTargetTree.EmergencyMoveDestination(view, army, state);
            tierLabel = dest is null ? null : "emergency move";
        }

        if (dest is not { } target)
        {
            // Boxed in: every distinct tile is unreachable. The Hazards' "Staying put" branch — the AI
            // is not idle by choice; nothing is reachable and the log records that explicitly.
            if (boxedInLogged.Add(armyId))
            {
                log.Add(Inv("no reachable move for {0}: army stays put", armyId));
            }

            return;
        }

        var rationale = tierLabel is null
            ? Inv("garrison fallback {0} toward ({1}, {2})", armyId, target.X, target.Y)
            : Inv("emergency move {0} toward ({1}, {2}): no garrison destination is reachable", armyId, target.X, target.Y);

        var command = AiArmyTargetTree.MarchCommand(view, army, new(target.X, target.Y));
        if (command is null) return;
        // Research46f1b20: EBE8's walk at 0x44ECD6 is another measured D734 city caller.
        if (faithful) command = command with { EndCheck = OriginalWalkEndCheck.City,
            InheritFailedIntermediate = inheritFailedIntermediate };
        var candidate = AiCandidate.Single(
            AiPhase.Military,
            AiCandidate.ApproachKind,
            command,
            ruleset.Ai.MinimumActionScore,
            rationale,
            armyId);

        var before = state;
        var execution = Execute(state, ruleset, view.World, commands, events, candidate, log);
        state = execution.State;

        if (!AiSubstantiveState.AreEquivalent(before, state))
        {
            issued += execution.Issued;
        }

        rejected += execution.Rejected;
        mismatches += execution.Mismatches;

        if (execution.Issued > 0)
        {
            marched.Add(armyId);
            if (state.ArmyById(armyId) is { } ended)
                log.Add(Inv("{0} moved {1} to ({2}, {3})", tierLabel ?? "garrison fallback", armyId, ended.X, ended.Y));
            else
                log.Add(Inv("{0}: {1} no longer exists", tierLabel ?? "garrison fallback", armyId));
        }
    }

    private static ExecutionResult Execute(
        GameState state,
        Ruleset ruleset,
        World world,
        ICommandDispatch commands,
        IEventSink events,
        AiCandidate candidate,
        List<string> log)
    {
        var issued = 0;
        var rejected = 0;
        var mismatches = 0;
        var failedIntermediateSearch = false;

        foreach (var command in candidate.Commands)
        {
            if (LegalityProbe(state, ruleset, command) is { } refusal)
            {
                // Only reachable for the second half of a declare-then-attack pair: the projection said
                // the attack would be legal and the real declaration produced something else. Recorded
                // and abandoned -- never sent, because sending it would be a rejected command.
                mismatches++;
                log.Add(Inv(
                    "ABANDONED {0}: probe refused after the declaration landed ({1}: {2})",
                    command.Kind, refusal.Code, refusal.Message));
                break;
            }

            var result = commands.Dispatch(state, command, events);
            issued++;
            if (result.IsRejected)
            {
                rejected++;
                log.Add(Inv(
                    "REJECTED {0} ({1}): {2}", command.Kind, result.Code, result.Rejection!.Message));
                break;
            }

            if (command is MoveArmyCommand { Walk: MoveWalkPolicy.AiContinuation } march
                && state.ArmyById(march.ArmyId) is { } before)
                events.Publish(new OriginalArmyMarchDispatched(march.ArmyId, march.IssuingNationId,
                    before.X, before.Y, march.X, march.Y, march.TargetX ?? march.X, march.TargetY ?? march.Y));
            state = result.State;
            if (command is MoveArmyCommand walkResult)
                failedIntermediateSearch = result.Events.OfType<OriginalArmyIntermediateSearchFailed>()
                    .Any(e => e.ArmyId == walkResult.ArmyId);
            log.Add(Inv("  issued {0}", command.Kind));
            if (command is MoveArmyCommand { Walk: MoveWalkPolicy.AiContinuation, EndCheck: not OriginalWalkEndCheck.None } marchContact
                && result.Events.OfType<OriginalArmyWalkContactReached>().FirstOrDefault() is { } contact
                && contact.ArmyId == marchContact.ArmyId
                && contact.EndCheck == marchContact.EndCheck
                && contact.TargetX == (marchContact.TargetX ?? marchContact.X)
                && contact.TargetY == (marchContact.TargetY ?? marchContact.Y)
                && OriginalArmyWalkContact.Find(state, ruleset, world, marchContact.IssuingNationId,
                    contact.ArmyId, new(contact.TargetX, contact.TargetY), contact.EndCheck) is { } attack)
            {
                log.Add(Inv("original walk end contact {0} at ({1}, {2})", contact.ArmyId, contact.TargetX, contact.TargetY));
                var followup = Execute(state, ruleset, world, commands, events,
                    AiCandidate.Single(AiPhase.Military, attack.Kind, attack, candidate.Score, "original D734 end check", contact.ArmyId), log);
                state = followup.State; issued += followup.Issued;
                rejected += followup.Rejected; mismatches += followup.Mismatches;
                if (followup.Rejected > 0 || commands is IAiBattleInterruption { ArmyPhaseInterrupted: true }) break;
            }
        }

        return new ExecutionResult(state, issued, rejected, mismatches, failedIntermediateSearch);
    }

    /// <summary>
    /// T54's advance probe, applied to whichever of the three attack commands this is. Returns
    /// <see langword="null"/> for every other command kind, because for those the candidate generator's
    /// own gates are the whole check and there is no second, shared probe to call.
    /// </summary>
    private static CommandRejection? LegalityProbe(GameState state, Ruleset ruleset, ICommand command) =>
        command switch
        {
            AttackArmyCommand attack => AttackLegality.Check(state, ruleset, attack),
            BesiegeCityCommand siege => AttackLegality.Check(state, ruleset, siege),
            AttackFleetCommand naval => AttackLegality.Check(state, ruleset, naval),
            _ => null,
        };
}
