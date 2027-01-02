using System.Globalization;
using IC2.Engine.Armies;
using IC2.Engine.Armies.Commands;
using IC2.Engine.Battle.Commands;
using IC2.Engine.Cities.Orders;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy.Commands;
using IC2.Engine.Economy.Commands;
using IC2.Engine.Model;
using IC2.Engine.Naval.Commands;
using IC2.Engine.News;
using IC2.Engine.Persistence;
using IC2.Engine.Recruitment.Commands;
using IC2.Engine.Serialization;

namespace IC2.Engine.Presentation;

/// <summary>
/// <c>docs/task-catalogue.md</c> T23 Done-when 1: extends <see cref="GameSession"/>'s command set from
/// T41's two (<c>move</c>, <c>buy</c>) to every command type the engine declares. Every verb here follows
/// the same shape T41 established: parse the line, build the real typed <see cref="ICommand"/>, dispatch
/// it through the same <see cref="CommandDispatcher"/> a Godot seat will use, and route the result's
/// events through T10's <see cref="NewsLogWriter.Append(GameState, IEnumerable{DomainEvent}, NewsLogRules, Func{string, string}?)"/>
/// exactly as T41's <c>HandleMove</c>/<c>HandleBuy</c> already do (the hazard this task's entry names:
/// "events from commands dispatched between runs never reach <see cref="SystemContext.PublishedEvents"/>").
/// </summary>
/// <remarks>
/// <para>
/// <strong>The rendering is deliberately generic.</strong> <c>move</c> and <c>buy</c> keep their own
/// bespoke, richly-worded lines (T41's contract, and <c>SupplyPurchaseDemoTests</c> pins their exact
/// wording), but every command added here prints only <c>"{kind} accepted."</c> or
/// <c>"{kind} rejected ({code}): {message}"</c> — <see cref="IssueCommand"/>, used by every method below.
/// Twenty-four more bespoke renderers would each be a place a future change to an event's shape could
/// silently stop being exercised by anything; a generic renderer built from <see cref="ICommand.Kind"/>
/// and the dispatcher's own typed result cannot drift from what actually happened, and it is what proves
/// Done-when 1's determinism claim just as well as prose would — the golden transcript pins the exact
/// kind, code and message for every line.
/// </para>
/// <para>
/// <strong>Not every order in the demo script succeeds, and that is by design.</strong> The toy scenario
/// starts each nation with one army and one fleet, no mercenary pool, no queued recruitment slots and no
/// pending diplomatic offer, so several of these commands are legitimately refused by their own gates —
/// exactly the same typed rejection a Godot seat would see. Only <c>battle.attack-army</c>,
/// <c>battle.besiege-city</c> and <c>battle.attack-fleet</c> draw from <see cref="CommandContext.Rng"/> (T16's
/// resolver); every other command here is deterministic by construction (confirmed by inspection: no
/// <c>Armies</c>, <c>Naval</c>, <c>Recruitment</c>, <c>Diplomacy</c> or <c>Cities/Orders</c> command handler
/// reads <see cref="CommandContext.Rng"/>). The demo script therefore issues the three battle commands
/// against a target that fails a gate <em>before</em> the resolver ever runs (an army or fleet attacking
/// itself, a siege on the issuer's own city) — proving the command is wired in through a real typed
/// rejection without adding a fourth random draw to a transcript whose seed-sensitivity is already pinned
/// exactly (<see cref="Tests.Presentation.GameSessionTests"/>). The composed declare-war-then-attack
/// behaviour Done-when 4's #221 settles is proven instead by dedicated tests
/// (<c>AttackComposesDeclareWarTests</c>), independent of the golden transcript.
/// </para>
/// </remarks>
public sealed partial class GameSession
{
    /// <summary>
    /// Dispatches <paramref name="command"/> and renders a generic outcome line — see this class's
    /// remarks for why every command added by this task shares one renderer.
    /// </summary>
    /// <remarks>
    /// <strong>The single choke point every mutating command here funnels through</strong> is exactly why
    /// <c>docs/tasks/T83.md</c>'s watch-mode/seat-lost gate (<see cref="IsWatchModeActive"/>) lives here
    /// rather than as a verb allowlist in <see cref="Submit"/> — review round 1, N5: gating a fixed list of
    /// verb strings could not tell an unrecognised verb (a typo) from a real, refused command, so a typo
    /// like <c>stauts</c> was reported as a watch-mode rejection instead of "Unknown command". Gating here
    /// instead means an unrecognised verb never reaches this method at all, and still falls through to
    /// <see cref="Submit"/>'s own <c>default</c> case. <see cref="HandleMove"/> and <see cref="HandleBuy"/>
    /// gate themselves the same way, being the only two mutating commands that do not call this method.
    /// </remarks>
    private IReadOnlyList<string> IssueCommand(ICommand command)
    {
        if (IsWatchModeActive)
        {
            return new[] { WatchModeRejectionLine(command.Kind) };
        }

        var nationsBeforeDispatch = State.Nations;
        var result = command is AttackArmyCommand && UsesAutomaticFieldBattles
            ? new ObserverBattleDispatch(this, _dispatcher).Dispatch(State, command)
            : _dispatcher.Dispatch(State, command);
        LastDialogCommandResult = result;
        LastOrderResult = result;
        if (result.IsRejected)
        {
            return new[] { $"{command.Kind} rejected ({result.Code}): {result.Rejection!.Message}" };
        }

        // T149: every accepted dispatch flows through EventsPublished (Sol's review of PR 793, R2/R4).
        // Rejected commands do not raise events -- the dispatcher's contract discards a refused
        // command's buffer before it ever reaches result.Events.
        AccumulateEvents(result.Events);

        State = NewsLogWriter.Append(result.State, result.Events, Ruleset.NewsLog);

        var lines = new List<string> { $"{command.Kind} accepted." };
        lines.AddRange(HumanSupportRefusalLines(result.Events));
        foreach (var transfer in result.Events.OfType<ArmyTransferUnitsResolved>().Where(t => t.NotMoved.Count > 0))
        {
            lines.Add($"Moved {transfer.Moved} of {transfer.Requested} unit moves.");
            lines.AddRange(ArmyTransferUnitAdmission.RefusalMessages(transfer.NotMoved, Ruleset)
                .Select(message => "Not moved: " + message));
        }

        // T88 (DoD 3, Hazard 1): a human-issued attack-army command is one of the two places a battle can
        // raise a post-battle treaty for the human -- the other is an AI seat's own turn, captured from
        // PlayUntilOneFullLapOrRepeat instead. A no-op for every command that is not a battle (the vast
        // majority of what flows through this one choke point), since none of them can publish
        // Battle.PeaceTreatyOffered.
        CapturePeaceTreatyOfferIfAny(lines, result.Events);
        CaptureBattleResultsIfAny(result.Events);

        // T87 (DoD 3): a human-issued capture (besiege-city, attack-army/attack-fleet's own cascade) can
        // eliminate a *different* human seat outright -- only reachable in hotseat, since the CLI's own
        // --seat mode never has a second human seat to eliminate.
        // AnnounceAndAdoptWatchModeIfSeatIsLost only ever speaks for the CLI's own --seat nation, so this
        // is the one place left that shows the fall message for anyone else, and the one place a human
        // command (rather than a played AI turn or this task's own turn-start check) can be the last thing
        // that leaves no human seat at all.
        AppendFallMessagesForNewlyLostHumanSeats(lines, nationsBeforeDispatch);
        AnnounceGameOverIfNoHumanSeatRemains(lines);

        return lines;
    }

    /// <summary>
    /// <c>peace-yes</c>/<c>peace-no</c> (T88, DoD 3): answers the pending offer addressed to the active
    /// seat, if any, read from <see cref="GameSession._pendingPeaceTreatyOffers"/>'s own per-human slot
    /// (T87, N-g). Yes dispatches <see cref="Diplomacy.Commands.AcceptPeaceTreatyCommand"/>, which always
    /// writes the honourable peace and its news, never reparations
    /// (<see cref="Diplomacy.PeaceTreatySystem.ApplyHumanConsentedPeace"/>'s own remarks). No writes
    /// nothing at all -- the war simply continues, exactly as the report's own "<c>TBattlePols_No</c> sets
    /// <c>ModalResult 7</c> and does nothing else" reads. An answer from the offer's own human clears its
    /// own slot, whether or not the underlying command turns out to still be legal (see
    /// <see cref="Diplomacy.Commands.AcceptPeaceTreatyRejections.NotAtWar"/>'s own remarks for the one way
    /// that can happen). <strong>Rework round 3, R3:</strong> this method alone does not guarantee a stale
    /// offer is never left pending forever -- an answer from anyone else is refused without touching it
    /// (see below), so if the offer's own human is eliminated and can never answer again, this method
    /// never clears it either; <see cref="GameSession.CapturePeaceTreatyOfferIfAny"/> is what drops that
    /// offer, not this one. <strong>T87 (bug #380):</strong> a deposed human with a pending offer <em>can</em>
    /// occur now that human deposition is checked before a seat's own prompt, not only at that seat's own
    /// <c>end</c> — the same method also drops it, via the widened <see cref="GameSession.IsOfferedHumanGone"/>.
    /// </summary>
    /// <remarks>
    /// Rework round 2, R1: this only answers on the offer's own
    /// <see cref="PendingPeaceTreatyOffer.OfferedHumanNationId"/>'s behalf. Before T87 this was a runtime
    /// check ("checked before either branch, so a mismatch refuses without touching the pending offer at
    /// all"); T87's per-seat dictionary makes it true by construction instead -- the active seat's own id
    /// is the lookup key, so a lookup miss already means "nothing pending for you", never "something
    /// pending for someone else that this call might touch by mistake" (round 1's own regression: a
    /// wrong-seat "yes" reaching <see cref="Diplomacy.Commands.AcceptPeaceTreatyRejections.IssuerNotPartyToTreaty"/>
    /// dispatched anyway with <c>State.ActiveNationId</c> as the issuer, using the offer up on a
    /// rejection). In hotseat, the CLI can pause on a human who is not this offer's own party -- an AI
    /// seat's battle against human A can leave the loop stopped at human B's prompt next -- and B's own
    /// slot is simply empty, or holds B's own, unrelated offer; either way this method only ever touches
    /// the active seat's own entry.
    /// </remarks>
    private IReadOnlyList<string> HandlePeaceTreatyAnswer(string[] tokens, bool accept)
    {
        if (tokens.Length != 1)
        {
            return new[] { $"Usage: {(accept ? "peace-yes" : "peace-no")}" };
        }

        if (!_pendingPeaceTreatyOffers.TryGetValue(State.ActiveNationId, out var pending))
        {
            // T87, N-g: naming who a stray offer is "addressed to" only when exactly one is live and it
            // is not this seat's own -- unambiguous either way. With more than one human seat's own offer
            // pending at once, picking one from a dictionary whose enumeration order the language does not
            // guarantee would make this line non-deterministic; a bare "not pending" is exactly as true.
            return _pendingPeaceTreatyOffers.Count == 1
                ? new[]
                {
                    $"This peace treaty offer is addressed to "
                    + $"{NationDisplay(_pendingPeaceTreatyOffers.Values.Single().OfferedHumanNationId)}, not you.",
                }
                : new[] { "There is no pending peace treaty offer." };
        }

        _pendingPeaceTreatyOffers.Remove(State.ActiveNationId);

        if (!accept)
        {
            LastOrderResult = CommandResult.Accepted(State, "diplomacy.decline-peace-treaty", ValueList<DomainEvent>.Empty);
            return new[] { "Peace treaty declined. The war continues." };
        }

        return IssueCommand(
            new AcceptPeaceTreatyCommand(State.ActiveNationId, pending.WinnerNationId, pending.LoserNationId));
    }

    /// <summary>
    /// Runs an attack, siege or fleet-attack order, composing T19's <see cref="DeclareWarCommand"/> ahead
    /// of it when the two nations are not already at war — <c>docs/task-catalogue.md</c> T23 Done-when 4,
    /// follow-up <see href="https://github.com/diegoami/imperial_conquest_2/issues/221">#221</see>. The
    /// original auto-declares war in the same click that orders the attack (<c>AttackLegality</c>'s own
    /// remarks: "Attacking IS declaring war"); this engine spells that as two commands, because T54's own
    /// decoupling guard refuses to let a file under <c>Battle/Commands</c> name the diplomacy namespace.
    /// This is where the two are composed back together — at the CLI boundary, which <em>can</em> see
    /// both. A caller that wants the declaration as its own order still has the standalone
    /// <c>declare-war</c> verb; this composition never runs when the two nations are already at war, when
    /// the target cannot be resolved (the attack command's own gates report that instead), or when the
    /// target is the issuing nation itself.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Review round 1, B2 (a regression this fixes): the watch-mode/seat-lost gate has to run
    /// before this method ever dispatches anything</strong>, not only before the attack/siege command that
    /// follows it. This method's own <see cref="_dispatcher"/> call is a second, separate dispatch outside
    /// <see cref="IssueCommand"/>'s choke point, so gating only the attack/siege command itself left a
    /// live path for a watch-mode or seat-lost session to still declare war "for free" ahead of a refused
    /// attack (proof, round 1's re-review: the real CLI in watch mode accepted
    /// <c>diplomacy.declare-war</c> from <c>besiege-city</c> even though the siege itself was correctly
    /// refused). Gating here, first, closes it at the source rather than requiring every future caller of
    /// this method to remember to gate ahead of it.
    /// </para>
    /// <para>
    /// <strong>T135 (bug <see href="https://github.com/diegoami/imperial_conquest_2/issues/579">#579</see>):
    /// the declaration and the attack commit together or not at all.</strong> This method used to dispatch
    /// the declaration, commit its state and news, and only then run the attack's own legality check — so
    /// an attack the engine then refused (a siege on a non-adjacent city, an army that is not adjacent, a
    /// fleet docked at its own city) left the war in place and cascaded it to the target's allies. It now
    /// keeps the state from before the order, decides the declaration against that state, and runs the
    /// attack against the candidate the declaration produced, so the attack's own war gate sees the war it
    /// needs; if the attack is refused, nothing of the declaration is committed: the state is put back
    /// (Hazards: restore, don't recompute) and the output is the attack's own rejection line alone, with no
    /// declaration line. A refused command appends no news and captures no battle, and the session's own
    /// event sink is a <see cref="NullEventSink"/>, so the restore leaves no other side effect to undo. The
    /// original never declares a war its attack then refuses — its refusals all come before its prompt
    /// (<c>TUnitMap_SelectUnit</c>); the engine's handlers also refuse cases the original has no branch for,
    /// and for those this shape is <c>[designed]</c>.
    /// </para>
    /// </remarks>
    /// <param name="command">The attack, siege or fleet-attack command to run.</param>
    /// <param name="targetNationId">
    /// The target's owner, resolved by the caller before the order; <see langword="null"/> when the target
    /// does not resolve, in which case the attack's own gates report that.
    /// </param>
    /// <returns>The command's own outcome lines, with the composed declaration's line ahead of an accepted
    /// attack's — or the rejection line alone when the attack is refused.</returns>
    private IReadOnlyList<string> ComposeDeclareWarIfNeeded(ICommand command, string? targetNationId)
    {
        if (targetNationId is null
            || string.Equals(targetNationId, State.ActiveNationId, StringComparison.Ordinal)
            || IsAtWar(State.ActiveNationId, targetNationId))
        {
            return IssueCommand(command);
        }

        if (IsWatchModeActive)
        {
            // The watch-mode/seat-lost rejection the attack itself would report; composed here so a gated
            // session never even decides the declaration.
            return IssueCommand(command);
        }

        var observationCheckpoint = _strategicTimeline.Mark();
        var before = State;
        var declare = new DeclareWarCommand(State.ActiveNationId, targetNationId);
        var declared = _dispatcher.Dispatch(before, declare);
        if (declared.IsRejected)
        {
            // Left for the attack's own gates to report -- declaring war is not itself the order issued.
            return IssueCommand(command);
        }

        State = NewsLogWriter.Append(declared.State, declared.Events, Ruleset.NewsLog);
        var candidate = State;

        var attackLines = IssueCommand(command);

        // An accepted command always commits a state of its own (the dispatcher advances the random seed
        // with a `with`-copy), so the session's own state still being the candidate means IssueCommand
        // refused it and left the state exactly as it found it. Only then does the refusal have to undo the
        // declaration: put the state from before the order back and report the attack's own line alone.
        if (ReferenceEquals(State, candidate))
        {
            _strategicTimeline.Discard(observationCheckpoint);
            State = before;
            return attackLines;
        }

        var lines = new List<string> { $"{declare.Kind} accepted (composed ahead of the attack)." };
        lines.AddRange(attackLines);
        return lines;
    }

    // ---- battle (T54) ----

    private IReadOnlyList<string> HandleAttackArmy(string[] tokens)
    {
        if (tokens.Length != 3)
        {
            return new[] { "Usage: attack-army <army> <target-army>" };
        }

        // T125: under HumanBattles = Tactical a human's attack opens the battle on the board instead.
        if (TryOpenTacticalBattle(tokens[1], tokens[2]) is { } opened)
        {
            return opened;
        }

        return ComposeDeclareWarIfNeeded(
            new AttackArmyCommand(State.ActiveNationId, tokens[1], tokens[2]),
            State.ArmyById(tokens[2])?.Nation);
    }

    // ---- the tactical battle (T125) ----

    /// <summary>The routed verb for a line refused while a tactical battle is open; it contains a space, so no typed verb can equal it.</summary>
    private const string BattleOpenRefusedVerb = " battle-open";

    private TacticalBattleSession? _battle;
    private long _tacticalBattleSequence;
    private readonly List<TacticalBattleFrame> _pendingTacticalTimeline = new();
    private string NextTacticalBattleIdentity() => $"tactical:{++_tacticalBattleSequence}";

    private IC2.Engine.Battle.Tactical.TacticalBattleReport? _pendingTacticalReport;

    /// <summary>
    /// The tactical battle that is open, or <see langword="null"/>. For the battle screen (T127); every order also
    /// goes through <see cref="Submit"/> as a <c>battle</c> line, which is how the CLI gives them.
    /// </summary>
    public TacticalBattleView? OpenTacticalBattle => _battle?.View();

    /// <summary><c>battle place</c> as a method for the UI: the same line, the same output.</summary>
    /// <param name="unit">The unit's slot.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattlePlace(int unit, int x, int y) =>
        Submit(string.Create(CultureInfo.InvariantCulture, $"battle place {unit} {x} {y}"));

    /// <summary><c>battle move</c> as a method for the UI.</summary>
    /// <param name="unit">The unit's slot.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleMove(int unit, int x, int y) =>
        Submit(string.Create(CultureInfo.InvariantCulture, $"battle move {unit} {x} {y}"));

    /// <summary><c>battle attack</c> as a method for the UI (sets a melee target).</summary>
    /// <param name="unit">The unit's slot.</param>
    /// <param name="enemy">The enemy's slot.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleAttack(int unit, int enemy) =>
        Submit(string.Create(CultureInfo.InvariantCulture, $"battle attack {unit} {enemy}"));

    /// <summary><c>battle shoot</c> as a method for the UI.</summary>
    /// <param name="unit">The shooter's slot.</param>
    /// <param name="enemy">The enemy's slot.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleShoot(int unit, int enemy) =>
        Submit(string.Create(CultureInfo.InvariantCulture, $"battle shoot {unit} {enemy}"));

    /// <summary><c>battle clear</c> as a method for the UI.</summary>
    /// <param name="unit">The unit's slot.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleClear(int unit) =>
        Submit(string.Create(CultureInfo.InvariantCulture, $"battle clear {unit}"));

    /// <summary><c>battle end</c> as a method for the UI.</summary>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleEnd() => Submit("battle end");

    /// <summary><c>battle general on|focus-v2|off</c> as a method for the UI.</summary>
    /// <param name="on">Whether <em>Computer general</em> is turned on.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleGeneral(bool on, bool improved = false) =>
        Submit(!on ? "battle general off" : improved ? "battle general focus-v2" : "battle general on");

    /// <summary><c>battle surrender</c> as a method for the UI; <paramref name="confirmed"/> is the confirmation.</summary>
    /// <param name="confirmed">Whether the player confirmed.</param>
    /// <returns>What <see cref="Submit"/> returns for the line.</returns>
    public SessionOutput BattleSurrender(bool confirmed) => Submit(confirmed ? "battle surrender yes" : "battle surrender");

    private string RouteVerb(string verb) =>
        _battle is not null && verb is not ("help" or "quit" or "save" or "battle") ? BattleOpenRefusedVerb : verb;

    private SessionOutput WithTacticalBattle(SessionOutput output)
    {
        var report = _pendingTacticalReport;
        _pendingTacticalReport = null;
        if (_battle is not null) _pendingTacticalTimeline.AddRange(_battle.DrainTimeline());
        var timeline = IC2.Engine.Model.ValueList.From(_pendingTacticalTimeline);
        _pendingTacticalTimeline.Clear();
        LastTacticalTimeline = timeline;
        LastObserverBattles = ValueList.From(_observerBattlesThisCall);
        var rewound = _tacticalRewound;
        _tacticalRewound = false;
        return output with { OpenBattleView = _battle?.View(), EndedBattleReport = report, TacticalTimeline = timeline,
            TacticalRewound = rewound, ObserverBattles = LastObserverBattles };
    }

    private static IReadOnlyList<string> RefuseWhileBattleOpen(string verb) =>
        new[]
        {
            $"A battle is open: '{verb}' is refused until it ends. Use the battle verbs "
            + "(battle show | place | move | attack | shoot | clear | end | general on|focus-v2|off | surrender), help, save or quit.",
        };

    private IReadOnlyList<string> RenderBattleHelpRows() =>
        _battle is null
            ? Array.Empty<string>()
            : new[]
            {
                "A tactical battle is open. Every other line is refused until it ends, except help, save and quit:",
                "  battle show - show the board and both sides' units (units are named by slot number)",
                "  battle place <unit> <x> <y> - during placement, move one of your units to an empty cell of your home rows",
                "  battle move <unit> <x> <y> - walk one of your units toward an empty cell",
                "  battle attack <unit> <enemy> - set an adjacent enemy as the unit's melee target",
                "  battle shoot <unit> <enemy> - shoot an enemy within range",
                "  battle clear <unit> - clear the unit's melee target",
                "  battle end - end your half-round",
                "  battle general on|focus-v2|off - let the computer general play your side, or take it back",
                "  battle surrender - surrender (asks to confirm with 'battle surrender yes')",
            };

    /// <summary>
    /// The tactical branch of <c>attack-army</c> (T125; <c>FUN_0044AEE4</c>): under <see cref="HumanBattleMode.Tactical"/>,
    /// a legal attack by or on a human seat zeroes the attacker's moves and opens the battle instead of dispatching
    /// <see cref="AttackArmyCommand"/>. Returns <see langword="null"/> whenever the instant path applies (the mode is
    /// instant, the session is in watch mode, no side is human, the board cannot host the armies, or the order is
    /// illegal -- the ordinary path then reports the refusal), leaving the state untouched.
    /// </summary>
    /// <remarks>
    /// The war the order declares (as <see cref="ComposeDeclareWarIfNeeded"/> does, "attacking IS declaring war") is
    /// committed only together with an opened battle, so a refused attack leaves no declaration behind.
    /// </remarks>
    private IReadOnlyList<string>? TryOpenTacticalBattle(string attackerArmyId, string defenderArmyId)
    {
        if (HumanBattles != HumanBattleMode.Tactical || IsWatchModeActive)
        {
            return null;
        }

        var targetNationId = State.ArmyById(defenderArmyId)?.Nation;
        if (targetNationId is null || string.Equals(targetNationId, State.ActiveNationId, StringComparison.Ordinal))
        {
            return null;
        }

        var observationCheckpoint = _strategicTimeline.Mark();
        var command = new AttackArmyCommand(State.ActiveNationId, attackerArmyId, defenderArmyId);
        var candidate = State;
        var lines = new List<string>();
        IReadOnlyList<DomainEvent> declaredEvents = Array.Empty<DomainEvent>();
        if (!IsAtWar(State.ActiveNationId, targetNationId))
        {
            var declare = new DeclareWarCommand(State.ActiveNationId, targetNationId);
            var declared = _dispatcher.Dispatch(State, declare);
            if (declared.IsRejected)
            {
                return null;
            }

            candidate = NewsLogWriter.Append(declared.State, declared.Events, Ruleset.NewsLog);
            declaredEvents = declared.Events;
            lines.Add($"{declare.Kind} accepted (composed ahead of the attack).");
        }

        if (AttackLegality.Check(candidate, Ruleset, command) is not null)
        {
            _strategicTimeline.Discard(observationCheckpoint);
            return null;
        }

        var attacker = candidate.ArmyById(attackerArmyId);
        var defender = candidate.ArmyById(defenderArmyId);
        var humanSide = attacker is not null && defender is not null
                        && (candidate.NationById(attacker.Nation)?.Control == SeatControl.Human
                            || candidate.NationById(defender.Nation)?.Control == SeatControl.Human);
        if (!humanSide || !TacticalBattleSession.CanBeFought(candidate, attackerArmyId, defenderArmyId, Ruleset))
        {
            _strategicTimeline.Discard(observationCheckpoint);
            return null;
        }

        AccumulateEvents(declaredEvents);
        _battle = TacticalBattleSession.Open(candidate, attackerArmyId, defenderArmyId, Ruleset, out var opened, NextTacticalBattleIdentity());
        _strategicTimeline.Reconcile("human-battle-opening", candidate, opened);
        State = opened;

        lines.Add($"{command.Kind} accepted: the battle opens on the board.");
        lines.AddRange(_battle.ShowLines());
        if (_battle.IsOver)
        {
            FinishTacticalBattle(lines);
        }

        return lines;
    }

    /// <summary>
    /// <c>battle &lt;verb&gt; ...</c>: the human's orders of the open battle, each one human order of T123 (T125; the verbs
    /// are <strong>[designed]</strong>). Searched and found empty: <c>2026-10-04-decompiled-tactical-battle-rules.md</c> (the toolbar table and the
    /// Surrender, End turn and Computer general paragraphs) names the original's GUI controls (clicks on
    /// the grid, the eight toolbar buttons, the surrender confirmation "Are you sure you want to surrender ?") and no text command exists in any
    /// report or decompile, since the original has no command line. The words <c>show place move attack shoot clear end general on|focus-v2|off surrender [yes]</c>
    /// are therefore this CLI's default: one word per confirmed action of the report (placement, move, melee, shot, End turn, Computer general,
    /// Surrender), with <c>yes</c> standing in for the confirmation dialog. A unit is named by its slot number, which <c>battle show</c> prints.
    /// </summary>
    private IReadOnlyList<string> HandleBattle(string[] tokens)
    {
        if (_battle is null)
        {
            return new[] { "There is no battle to fight." };
        }

        const string usage =
            "Usage: battle show | place <unit> <x> <y> | move <unit> <x> <y> | attack <unit> <enemy> | shoot <unit> <enemy> "
            + "| clear <unit> | end | general on|focus-v2|off | surrender [yes]";

        if (tokens.Length < 2)
        {
            return new[] { usage };
        }

        if (tokens.Length == 2 && tokens[1].Equals("undo", StringComparison.OrdinalIgnoreCase)) return UndoTacticalAction();
        if (tokens.Length == 2 && tokens[1].Equals("accept", StringComparison.OrdinalIgnoreCase)) return AcceptTacticalConclusion();
        if (_undoConclusion is not null) return new[] { "Choose Undo or acknowledge the battle result before giving another order." };

        var undoBefore = CaptureTacticalUndo();
        TacticalBattleOrderResult? result;
        switch (tokens[1].ToLowerInvariant())
        {
            case "show" when tokens.Length == 2:
                return _battle.ShowLines();
            case "place" when TryInts(tokens, 3, out var p):
                result = _battle.Place(p[0], p[1], p[2]);
                break;
            case "move" when TryInts(tokens, 3, out var m):
                result = _battle.Move(m[0], m[1], m[2]);
                break;
            case "attack" when TryInts(tokens, 2, out var a):
                result = _battle.Attack(a[0], a[1]);
                break;
            case "shoot" when TryInts(tokens, 2, out var h):
                result = _battle.Shoot(h[0], h[1]);
                break;
            case "clear" when TryInts(tokens, 1, out var c):
                result = _battle.Clear(c[0]);
                break;
            case "end" when tokens.Length == 2:
                result = _battle.EndHalfRound();
                break;
            case "general" when tokens.Length == 3 && tokens[2].Equals("focus-v2", StringComparison.OrdinalIgnoreCase):
                result = _battle.GeneralOn(improved: true);
                break;
            case "general" when tokens.Length == 3 && tokens[2].Equals("on", StringComparison.OrdinalIgnoreCase):
                result = _battle.GeneralOn();
                break;
            case "general" when tokens.Length == 3 && tokens[2].Equals("off", StringComparison.OrdinalIgnoreCase):
                result = _battle.GeneralOff();
                break;
            case "surrender" when tokens.Length == 2:
                return new[]
                {
                    "Surrender? The surrendering side's units are removed and the battle is lost. "
                    + "Type 'battle surrender yes' to confirm.",
                };
            case "surrender" when tokens.Length == 3 && tokens[2].Equals("yes", StringComparison.OrdinalIgnoreCase):
                result = _battle.Surrender();
                break;
            default:
                return new[] { usage };
        }

        LastBattleOrderResult = result;
        _pendingTacticalTimeline.AddRange(result.Timeline);
        RetainTacticalUndo(undoBefore, result);
        var lines = new List<string>(result.Lines);
        if (result.Accepted && _battle.IsOver)
        {
            if (TacticalUndoEnabled) PreviewTacticalConclusion(lines);
            else FinishTacticalBattle(lines);
        }

        return lines;
    }

    private static bool TryInts(string[] tokens, int count, out int[] values)
    {
        values = new int[count];
        if (tokens.Length != count + 2)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (!int.TryParse(tokens[2 + i], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The end of a tactical battle: the write-back through <see cref="TacticalBattleSession.Conclude"/>, the news line,
    /// the peace treaty offer between a human and an AI side, and then every consequence that follows an instant battle
    /// today (the fall messages of a human seat the battle eliminated, the game-over check).
    /// </summary>
    private void FinishTacticalBattle(List<string> lines, TacticalBattleConclusion? prepared = null)
    {
        var battle = _battle!;
        if (_lap is { } lap)
        {
            FinishAiPhaseBattle(lines, battle, lap, prepared);
            return;
        }

        var strategicBefore = State;
        var nationsBefore = State.Nations;
        var conclusion = prepared ?? battle.Conclude(State, Ruleset, world: World);
        if (conclusion.State is null || conclusion.Report is null)
        {
            lines.Add($"The battle could not be written back: {conclusion.Rejection}");
            return;
        }

        AccumulateEvents(conclusion.Events);
        State = NewsLogWriter.Append(conclusion.State, conclusion.Events, Ruleset.NewsLog);
        _strategicTimeline.Reconcile("human-battle-completion", strategicBefore, State);
        _pendingTacticalReport = prepared is null ? conclusion.Report : null;
        _pendingTacticalTimeline.AddRange(battle.DrainTimeline());
        _battle = null;

        if (prepared is null) lines.AddRange(TacticalBattleSession.ReportLines(conclusion.Report, State));
        ResolveBattlePeace(lines, conclusion);
        AppendFallMessagesForNewlyLostHumanSeats(lines, nationsBefore);
        AnnounceGameOverIfNoHumanSeatRemains(lines);
    }

    /// <summary>
    /// Writes an AI-phase battle back on its opened state. Faithful commits the retained partial pass
    /// and battle result, then starts the same seat again. Other presets store the result for pre-turn
    /// replay. Both paths publish battle consequences before continuing the lap.
    /// </summary>
    private void FinishAiPhaseBattle(List<string> lines, TacticalBattleSession battle, AiLap lap, TacticalBattleConclusion? prepared = null)
    {
        var conclusion = prepared ?? battle.Conclude(lap.Opened!, Ruleset, world: World);
        if (conclusion.State is null || conclusion.Report is null)
        {
            lines.Add($"The battle could not be written back: {conclusion.Rejection}");
            return;
        }

        if (lap.RetainsPartial)
        {
            var before = State;
            var nationsBefore = State.Nations;
            State = NewsLogWriter.Append(conclusion.State, conclusion.Events, Ruleset.NewsLog);
            AccumulateEvents(conclusion.Events);
            _strategicTimeline.Battle(new AttackArmyCommand(lap.Seat, battle.Battle.AttackerArmyId,
                battle.Battle.DefenderArmyId), before, State, completed: true, conclusion.Events);
            _pendingTacticalReport = prepared is null ? conclusion.Report : null;
            _pendingTacticalTimeline.AddRange(battle.DrainTimeline());
            _battle = null;
            _lap = null;
            if (prepared is null) lines.AddRange(TacticalBattleSession.ReportLines(conclusion.Report, State));
            ResolveBattlePeace(lines, conclusion);
            AppendFallMessagesForNewlyLostHumanSeats(lines, nationsBefore);
            if (!AnnounceAndAdoptWatchModeIfSeatIsLost(lines) && !AnnounceGameOverIfNoHumanSeatRemains(lines))
                ResumeAiLap(lines, lap);
            return;
        }

        lap.Done.Add(new AiPhaseBattleResult(lap.AtAttack!, conclusion.State, conclusion.Events));
        _pendingTacticalReport = prepared is null ? conclusion.Report : null;
        _pendingTacticalTimeline.AddRange(battle.DrainTimeline());
        _battle = null;
        _lap = null;

        if (prepared is null) lines.AddRange(TacticalBattleSession.ReportLines(conclusion.Report, conclusion.State));
        ResumeAiLap(lines, lap);
    }

    /// <summary>An optional human-seat policy for modal battle offers, called before the interrupted turn resumes.</summary>
    public Func<string, int, bool>? BattlePeaceDecision { get; set; }

    private void ResolveBattlePeace(List<string> lines, TacticalBattleConclusion conclusion)
    {
        if (BattlePeaceDecision is null || !conclusion.PeaceOffered)
        {
            CapturePeaceTreatyOfferIfAny(lines, conclusion.Events);
            return;
        }

        var report = conclusion.Report!;
        var winner = State.NationById(report.WinnerNationId)!;
        var loser = State.NationById(report.LoserNationId)!;
        var (human, opponent) = winner.Control == SeatControl.Human ? (winner, loser) : (loser, winner);
        var accept = BattlePeaceDecision(opponent.Id, human.Unity);
        if (accept)
        {
            State = Diplomacy.PeaceTreatySystem.ApplyHumanConsentedPeace(State, Ruleset, World, winner.Id, loser.Id);
        }

        lines.Add($"Battle peace {opponent.Id} {(accept ? "yes" : "no")}");
    }

    private IReadOnlyList<string> HandleBesiegeCity(string[] tokens)
    {
        if (tokens.Length != 3)
        {
            return new[] { "Usage: besiege-city <army> <city>" };
        }

        return ComposeDeclareWarIfNeeded(
            new BesiegeCityCommand(State.ActiveNationId, tokens[1], tokens[2]),
            State.CityById(tokens[2])?.Owner);
    }

    private IReadOnlyList<string> HandleAttackFleet(string[] tokens)
    {
        if (tokens.Length != 3)
        {
            return new[] { "Usage: attack-fleet <fleet> <target-fleet>" };
        }

        return ComposeDeclareWarIfNeeded(
            new AttackFleetCommand(State.ActiveNationId, tokens[1], tokens[2]),
            State.FleetById(tokens[2])?.Nation);
    }

    // ---- armies ----

    private IReadOnlyList<string> HandleDisbandArmy(string[] tokens)
    {
        if (tokens.Length != 2)
        {
            return new[] { "Usage: disband-army <army>" };
        }

        return IssueCommand(new DisbandArmyCommand(State.ActiveNationId, tokens[1]));
    }

    private IReadOnlyList<string> HandleJoinArmies(string[] tokens)
    {
        if (tokens.Length != 3)
        {
            return new[] { "Usage: join-armies <survivor-army> <absorbed-army>" };
        }

        return IssueCommand(new JoinArmiesCommand(State.ActiveNationId, tokens[1], tokens[2]));
    }

    private IReadOnlyList<string> HandleJoinUnits(string[] tokens)
    {
        var indexes = new List<int>();
        for (var i = 2; i < tokens.Length; i++)
        {
            if (!int.TryParse(tokens[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                indexes.Clear();
                break;
            }

            indexes.Add(index);
        }

        if (indexes.Count < 2)
        {
            return new[] { "Usage: join-units <army> <unit-index> <unit-index> [<unit-index> ...]" };
        }

        return IssueCommand(new JoinUnitsCommand(State.ActiveNationId, tokens[1], indexes));
    }

    private IReadOnlyList<string> HandleSplitUnit(string[] tokens)
    {
        if (tokens.Length != 4
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unitIndex)
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var troops))
        {
            return new[] { "Usage: split-unit <army> <unit-index> <troops>" };
        }

        return IssueCommand(new SplitUnitCommand(State.ActiveNationId, tokens[1], unitIndex, troops));
    }

    private IReadOnlyList<string> HandleRenameUnit(string[] tokens)
    {
        if (tokens.Length < 4
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unitIndex))
        {
            return new[] { "Usage: rename-unit <army> <unit-index> <name>" };
        }

        // The name is free text and may contain spaces ("Legio I"); the tokenizer splits only on spaces, so
        // runs of spaces collapse to one on rejoin. A tab survives the split and is rejected anyway by
        // RenameUnitCommandHandler.IsValidName, as is a leading or trailing space.
        var name = string.Join(' ', tokens[3..]);
        return IssueCommand(new RenameUnitCommand(State.ActiveNationId, tokens[1], unitIndex, name));
    }

    private IReadOnlyList<string> HandleDisbandUnit(string[] tokens)
    {
        if (tokens.Length != 3
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unitIndex))
        {
            return new[] { "Usage: disband-unit <army> <unit-index>" };
        }

        return IssueCommand(new DisbandUnitCommand(State.ActiveNationId, tokens[1], unitIndex));
    }

    /// <summary>
    /// <c>split-army &lt;army&gt; &lt;new-army&gt; &lt;i,j,…&gt; [supply=&lt;tons&gt;] [money=&lt;talents&gt;]</c> —
    /// <c>docs/tasks/T141.md</c>. Only the option syntax is parsed here: the third token is a
    /// comma-separated list of non-negative unit indexes (a single index still parses), and
    /// <c>supply=</c>/<c>money=</c> are whole non-negative numbers, each at most once, both defaulting to
    /// 0. Everything the rules disallow — an unknown, foreign or embarked army, the minimum-unit and
    /// 198-army caps, an out-of-range index, amounts beyond the parent's stock or the receiver's purse
    /// bound, and the placement scan — is enforced by
    /// <see cref="IC2.Engine.Armies.Commands.SplitArmyCommandHandler"/> (which also runs the original's
    /// supply rebalance), so this method never restates it.
    /// </summary>
    private IReadOnlyList<string> HandleSplitArmy(string[] tokens)
    {
        const string usage =
            "Usage: split-army <army> <new-army> <i,j,...> [supply=<tons>] [money=<talents>]";

        if (tokens.Length < 4 || !TryParseUnitIndexes(tokens[3], out var unitIndexes))
        {
            return new[] { usage };
        }

        var supplyTons = 0;
        var money = 0;
        var seenOptions = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 4; i < tokens.Length; i++)
        {
            var separator = tokens[i].IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || separator == tokens[i].Length - 1)
            {
                return new[] { usage };
            }

            var key = tokens[i][..separator];
            var value = tokens[i][(separator + 1)..];
            if (!seenOptions.Add(key))
            {
                return new[] { usage };
            }

            switch (key)
            {
                case "supply":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out supplyTons)
                        || supplyTons < 0)
                    {
                        return new[] { usage };
                    }

                    break;
                case "money":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out money)
                        || money < 0)
                    {
                        return new[] { usage };
                    }

                    break;
                default:
                    return new[] { usage };
            }
        }

        return IssueCommand(new SplitArmyCommand(
            State.ActiveNationId, tokens[1], tokens[2], ValueList.From(unitIndexes),
            MoneyToNewArmy: money, SupplyTonsToNewArmy: supplyTons));

        // Kept local to this method: Owns permits changes here only within HandleSplitArmy.
        static bool TryParseUnitIndexes(string value, out List<int> indexes)
        {
            indexes = new List<int>();
            foreach (var part in value.Split(','))
            {
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
                    || index < 0)
                {
                    return false;
                }

                indexes.Add(index);
            }

            return true;
        }
    }

    /// <summary>
    /// <c>army-transfer &lt;selected&gt; &lt;partner&gt; [units=&lt;i,j,...&gt;] [supply=&lt;tons&gt;]
    /// [money=&lt;talents&gt;] [back-units=&lt;i,j,...&gt;] [back-supply=&lt;tons&gt;]
    /// [back-money=&lt;talents&gt;]</c> — <c>docs/tasks/T106.md</c> corrected by T117 to the original's one
    /// dialog <c>OK</c>, which carries both directions. Only the option syntax is parsed here (each option
    /// once, whole numbers, comma-separated non-negative unit indexes); everything the rules disallow — an
    /// unknown or foreign army, a distance other than 1, an out-of-range unit index, a giver that cannot
    /// cover the move, a composition cap, and the purse cap — is enforced by
    /// <see cref="IC2.Engine.Armies.Commands.ArmyTransferCommandHandler"/>, so this method never restates it.
    /// </summary>
    private IReadOnlyList<string> HandleArmyTransfer(string[] tokens)
    {
        const string usage =
            "Usage: army-transfer <selected> <partner> [units=<i,j,...>] [supply=<tons>] [money=<talents>] "
            + "[back-units=<i,j,...>] [back-supply=<tons>] [back-money=<talents>] [unit-steps=<a0:b,b1:a,...>]";

        if (tokens.Length < 3)
        {
            return new[] { usage };
        }

        var unitIndexes = new List<int>();
        var supplyTons = 0;
        var money = 0;
        var backUnitIndexes = new List<int>();
        var backSupplyTons = 0;
        var backMoney = 0;
        ValueList<ArmyTransferUnitStep>? unitSteps = null;
        var seenOptions = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 3; i < tokens.Length; i++)
        {
            var separator = tokens[i].IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || separator == tokens[i].Length - 1)
            {
                return new[] { usage };
            }

            var key = tokens[i][..separator];
            var value = tokens[i][(separator + 1)..];
            if (!seenOptions.Add(key))
            {
                return new[] { usage };
            }

            switch (key)
            {
                case "unit-steps":
                    var parsedSteps = new List<ArmyTransferUnitStep>();
                    foreach (var token in value.Split(','))
                    {
                        var parts = token.Split(':');
                        if (parts.Length != 2 || parts[0].Length < 2 || parts[0][0] is not ('a' or 'b')
                            || parts[1] is not ("a" or "b")
                            || !int.TryParse(parts[0][1..], NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                            return new[] { usage };
                        parsedSteps.Add(new ArmyTransferUnitStep(parts[0][0] == 'a', index, parts[1] == "b"));
                    }
                    unitSteps = ValueList.From(parsedSteps);
                    break;
                case "units":
                    if (!TryParseUnitIndexes(value, unitIndexes))
                    {
                        return new[] { usage };
                    }

                    break;
                case "back-units":
                    if (!TryParseUnitIndexes(value, backUnitIndexes))
                    {
                        return new[] { usage };
                    }

                    break;
                case "supply":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out supplyTons))
                    {
                        return new[] { usage };
                    }

                    break;
                case "back-supply":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out backSupplyTons))
                    {
                        return new[] { usage };
                    }

                    break;
                case "money":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out money))
                    {
                        return new[] { usage };
                    }

                    break;
                case "back-money":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out backMoney))
                    {
                        return new[] { usage };
                    }

                    break;
                default:
                    return new[] { usage };
            }
        }

        if (unitSteps is not null && (seenOptions.Contains("units") || seenOptions.Contains("back-units")))
            return new[] { usage };
        return IssueCommand(new ArmyTransferCommand(
            State.ActiveNationId, tokens[1], tokens[2], ValueList.From(unitIndexes), supplyTons, money,
            ValueList.From(backUnitIndexes), backSupplyTons, backMoney) { UnitSteps = unitSteps });

        // Kept local to this method: Owns permits changes here only within HandleArmyTransfer.
        static bool TryParseUnitIndexes(string value, List<int> into)
        {
            foreach (var part in value.Split(','))
            {
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
                    || index < 0)
                {
                    return false;
                }

                into.Add(index);
            }

            return true;
        }
    }

    // ---- cities ----

    private IReadOnlyList<string> HandleOrderCity(string[] tokens)
    {
        if (tokens.Length != 4
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var points))
        {
            return new[] { "Usage: order-city <city> <order-id> <points>" };
        }

        return IssueCommand(new OrderCityCommand(State.ActiveNationId, tokens[1], tokens[2], points));
    }

    // ---- economy ----

    /// <summary>
    /// <c>set-tax &lt;percent&gt;</c> — <c>docs/tasks/T103.md</c>. The only parse-level rule is that the
    /// percent is a whole integer: a blank or non-numeric argument never reaches the command layer and
    /// prints the usage line instead, leaving the state untouched. The inclusive 0–40 range is the
    /// ruleset's own <c>economy</c> bounds and is enforced by
    /// <see cref="IC2.Engine.Economy.Commands.SetTaxRateCommandHandler"/>, so this method never restates it.
    /// </summary>
    private IReadOnlyList<string> HandleSetTax(string[] tokens)
    {
        if (tokens.Length != 2
            || !int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            return new[] { "Usage: set-tax <percent>" };
        }

        return IssueCommand(new SetTaxRateCommand(State.ActiveNationId, percent));
    }

    /// <summary>
    /// <c>transfer-money &lt;unit&gt; &lt;amount&gt; [via &lt;fleet&gt;]</c> — <c>docs/tasks/T105.md</c>.
    /// The amount is a signed whole integer; a blank or non-numeric one never reaches the command layer and
    /// prints the usage line instead, leaving the state untouched. Everything else — whether the id is an
    /// army or fleet, whether it and the <c>via</c> fleet are the issuing nation's own, and the signed
    /// amount's 1,000 ceiling — is enforced by
    /// <see cref="IC2.Engine.Economy.Commands.TransferMoneyCommandHandler"/>, so this method never restates it.
    /// </summary>
    private IReadOnlyList<string> HandleTransferMoney(string[] tokens)
    {
        // transfer-money <unit> <amount>            (3 tokens)
        // transfer-money <unit> <amount> via <fleet> (5 tokens)
        var viaSyntaxOk = tokens.Length == 3
            || (tokens.Length == 5 && string.Equals(tokens[3], "via", StringComparison.Ordinal));
        if (!viaSyntaxOk
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount))
        {
            return new[] { "Usage: transfer-money <unit> <amount> [via <fleet>]" };
        }

        var viaFleetId = tokens.Length == 5 ? tokens[4] : null;
        return TransferMoney(new TransferMoneyCommand(State.ActiveNationId, tokens[1], amount, viaFleetId));
    }

    /// <summary>
    /// Dispatches one <see cref="TransferMoneyCommand"/> and renders the player-facing reply — fix #710.
    /// The reply names the amount actually moved (never the requested one as if it had happened), the
    /// funding and receiving purses, and, when the move was clamped, the amount asked for and the reason.
    /// <c>move</c> and <c>buy</c> are the session's other bespoke renderers; every other verb keeps the
    /// generic <c>"{kind} accepted."</c>.
    /// </summary>
    /// <remarks>
    /// <strong>The amount actually applied is the receiving purse's own before/after delta.</strong>
    /// <see cref="IC2.Engine.Economy.TreasuryPurseTransfer"/> is money-conserving, so that delta is exactly
    /// what left the funding side; the handler's own <c>AppliedTalents</c> is not returned to the session
    /// seam, so the delta is read off the two states instead of widening that seam. A rejection keeps the
    /// generic line <see cref="IssueCommand"/> would print.
    /// </remarks>
    private IReadOnlyList<string> TransferMoney(TransferMoneyCommand command)
    {
        if (IsWatchModeActive)
        {
            return new[] { WatchModeRejectionLine(command.Kind) };
        }

        var destinationBefore = MoneyOf(State, command.UnitId);
        var fundingBefore = command.Amount > 0
            ? command.ViaFleetId is null
                ? State.NationById(command.IssuingNationId)?.Treasury ?? 0
                : MoneyOf(State, command.ViaFleetId)
            : destinationBefore;

        var result = _dispatcher.Dispatch(State, command);
        LastOrderResult = result;
        if (result.IsRejected)
        {
            return new[] { $"{command.Kind} rejected ({result.Code}): {result.Rejection!.Message}" };
        }

        State = NewsLogWriter.Append(result.State, result.Events, Ruleset.NewsLog);
        var moved = MoneyOf(result.State, command.UnitId) - destinationBefore;

        return new[] { DescribeTransferMoney(command, moved, fundingBefore) };
    }

    /// <summary>
    /// The one sentence the session prints for an accepted <c>transfer-money</c> — fix #710. Always
    /// <c>"&lt;to&gt; received &lt;moved&gt; talents from &lt;from&gt;"</c> (written from the receiving side,
    /// so both purses are named without a direction branch), with the requested amount and the clamp's
    /// reason appended when the source's balance or the receiving purse's cap limited it.
    /// </summary>
    private string DescribeTransferMoney(TransferMoneyCommand command, int moved, int fundingBefore)
    {
        var counterparty = command.ViaFleetId is null ? "the treasury" : $"fleet {command.ViaFleetId}";
        var positive = command.Amount > 0;
        var from = positive ? counterparty : command.UnitId;
        var to = positive ? command.UnitId : counterparty;
        var requested = Math.Abs(command.Amount);

        if (moved == command.Amount)
        {
            return $"{to} received {requested} talents from {from}.";
        }

        var movedMagnitude = Math.Abs(moved);
        var reason = requested > Math.Max(0, fundingBefore)
            ? $"{from} held {fundingBefore}"
            : $"{to} is at its {Ruleset.Economy.PurseCapPerUnit}-talent cap";
        return $"{to} received {movedMagnitude} of {requested} requested talents from {from} ({reason}).";
    }

    /// <summary>The purse balance of an army or fleet id, or 0 when the id is neither.</summary>
    private static int MoneyOf(GameState state, string unitId) =>
        state.ArmyById(unitId)?.Money ?? state.FleetById(unitId)?.Money ?? 0;

    // ---- diplomacy ----

    private IReadOnlyList<string> HandleDeclareWar(string[] tokens)
    {
        if (tokens.Length != 2)
        {
            return new[] { "Usage: declare-war <nation>" };
        }

        return IssueCommand(new DeclareWarCommand(State.ActiveNationId, tokens[1]));
    }

    private IReadOnlyList<string> HandleMakePeace(string[] tokens)
    {
        if (tokens.Length != 2)
        {
            return new[] { "Usage: make-peace <nation>" };
        }

        return IssueCommand(new MakePeaceCommand(State.ActiveNationId, tokens[1]));
    }

    private IReadOnlyList<string> HandleProposeAlliance(string[] tokens)
    {
        if (tokens.Length != 2)
        {
            return new[] { "Usage: propose-alliance <nation>" };
        }

        return IssueCommand(new ProposeAllianceCommand(State.ActiveNationId, tokens[1]));
    }

    private IReadOnlyList<string> HandleProposeTrade(string[] tokens)
    {
        if (tokens.Length != 2)
        {
            return new[] { "Usage: propose-trade <nation>" };
        }

        return IssueCommand(new ProposeTradeCommand(State.ActiveNationId, tokens[1]));
    }

    private IReadOnlyList<string> HandleAcceptOffer(string[] tokens)
    {
        if (tokens.Length != 1)
        {
            return new[] { "Usage: accept-offer" };
        }

        return IssueCommand(new AcceptPendingOfferCommand(State.ActiveNationId));
    }

    private IReadOnlyList<string> HandleDeclineOffer(string[] tokens) => tokens.Length == 1
        ? IssueCommand(new DeclinePendingOfferCommand(State.ActiveNationId))
        : new[] { "Usage: decline-offer" };

    // ---- recruitment ----

    private IReadOnlyList<string> HandleMobilize(string[] tokens)
    {
        if (tokens.Length != 3
            || !int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var slotIndex))
        {
            return new[] { "Usage: mobilize <slot-index> <new-army>" };
        }

        return IssueCommand(new MobilizeRecruitSlotCommand(State.ActiveNationId, slotIndex, tokens[2]));
    }

    private IReadOnlyList<string> HandleHireMercenary(string[] tokens)
    {
        if (tokens.Length != 3
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var poolSlotIndex))
        {
            return new[] { "Usage: hire-mercenary <army> <pool-slot-index>" };
        }

        return IssueCommand(new HireMercenaryCommand(State.ActiveNationId, tokens[1], poolSlotIndex));
    }

    private IReadOnlyList<string> HandleRecruitStanding(string[] tokens)
    {
        if (tokens.Length != 4
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var troops))
        {
            return new[] { "Usage: recruit-standing <city> <unit-type> <troops>" };
        }

        return IssueCommand(new RecruitStandingUnitCommand(State.ActiveNationId, tokens[1], tokens[2], troops));
    }

    private IReadOnlyList<string> HandleDisbandSlot(string[] tokens)
    {
        if (tokens.Length != 2
            || !int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var slotIndex))
        {
            return new[] { "Usage: disband-slot <slot-index>" };
        }

        return IssueCommand(new DisbandRecruitmentSlotCommand(State.ActiveNationId, slotIndex));
    }

    // ---- naval ----

    private IReadOnlyList<string> HandleMoveFleet(string[] tokens)
    {
        if (tokens.Length != 4
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
        {
            return new[] { "Usage: move-fleet <fleet> <x> <y>" };
        }

        return IssueCommand(new MoveFleetCommand(State.ActiveNationId, tokens[1], x, y, HumanMoveWalk()));
    }

    private IReadOnlyList<string> HandleOrderFleet(string[] tokens)
    {
        if (tokens.Length != 4
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ships))
        {
            return new[] { "Usage: order-fleet <city> <ships> <new-fleet>" };
        }

        return IssueCommand(new OrderFleetCommand(State.ActiveNationId, tokens[1], ships, tokens[3]));
    }

    private IReadOnlyList<string> HandleRepairFleet(string[] tokens)
    {
        if (tokens.Length != 3
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var points))
        {
            return new[] { "Usage: repair-fleet <fleet> <points>" };
        }

        return IssueCommand(new RepairFleetCommand(State.ActiveNationId, tokens[1], points));
    }

    private IReadOnlyList<string> HandleScuttleFleet(string[] tokens)
    {
        if (tokens.Length != 2)
        {
            return new[] { "Usage: scuttle-fleet <fleet>" };
        }

        return IssueCommand(new ScuttleFleetCommand(State.ActiveNationId, tokens[1]));
    }

    /// <summary>
    /// <c>split-fleet &lt;fleet&gt; &lt;new-fleet&gt; &lt;ships&gt; [supply=&lt;tons&gt;] [money=&lt;talents&gt;]</c> —
    /// <c>docs/tasks/T141.md</c>. Only the option syntax is parsed here, exactly as
    /// <see cref="HandleSplitArmy"/> does: <c>supply=</c>/<c>money=</c> are whole non-negative numbers,
    /// each at most once, both defaulting to 0. Everything the rules disallow — an unknown or foreign
    /// fleet, an under-construction or army-carrying fleet, the minimum-ship and ship-count rules, amounts
    /// beyond the parent's stock, and the placement scan — is enforced by
    /// <see cref="IC2.Engine.Naval.Commands.SplitFleetCommandHandler"/>, so this method never restates it.
    /// </summary>
    private IReadOnlyList<string> HandleSplitFleet(string[] tokens)
    {
        const string usage =
            "Usage: split-fleet <fleet> <new-fleet> <ships> [supply=<tons>] [money=<talents>]";

        if (tokens.Length < 4
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var shipsToNewFleet))
        {
            return new[] { usage };
        }

        var supplyTons = 0;
        var money = 0;
        var seenOptions = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 4; i < tokens.Length; i++)
        {
            var separator = tokens[i].IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || separator == tokens[i].Length - 1)
            {
                return new[] { usage };
            }

            var key = tokens[i][..separator];
            var value = tokens[i][(separator + 1)..];
            if (!seenOptions.Add(key))
            {
                return new[] { usage };
            }

            switch (key)
            {
                case "supply":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out supplyTons)
                        || supplyTons < 0)
                    {
                        return new[] { usage };
                    }

                    break;
                case "money":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out money)
                        || money < 0)
                    {
                        return new[] { usage };
                    }

                    break;
                default:
                    return new[] { usage };
            }
        }

        return IssueCommand(new SplitFleetCommand(
            State.ActiveNationId, tokens[1], tokens[2], shipsToNewFleet,
            SupplyTonsToNewFleet: supplyTons, MoneyToNewFleet: money));
    }

    private IReadOnlyList<string> HandleJoinFleets(string[] tokens)
    {
        if (tokens.Length != 3)
        {
            return new[] { "Usage: join-fleets <survivor-fleet> <absorbed-fleet>" };
        }

        return IssueCommand(new JoinFleetsCommand(State.ActiveNationId, tokens[1], tokens[2]));
    }

    private IReadOnlyList<string> HandleEmbarkArmy(string[] tokens)
    {
        if (tokens.Length != 3)
        {
            return new[] { "Usage: embark-army <army> <fleet>" };
        }

        return IssueCommand(new EmbarkArmyCommand(State.ActiveNationId, tokens[1], tokens[2]));
    }

    /// <summary>
    /// <c>disembark-army &lt;army&gt; [&lt;x&gt; &lt;y&gt;]</c> — bug #594. The two-token form names no
    /// landing tile: an AI seat's own automatic branch then picks one, while a human seat is still refused
    /// with <see cref="IC2.Engine.Naval.Commands.DisembarkArmyRejections.LandingTileRequired"/> exactly as
    /// before. The four-token form names the landing tile, which the engine's own adjacency and passability
    /// gates still check — this parser restates neither. A malformed tile (non-numeric, a missing
    /// coordinate, or a negative one — bug #594 rework R1) never reaches the command layer and prints the
    /// usage line instead.
    /// </summary>
    private IReadOnlyList<string> HandleDisembarkArmy(string[] tokens)
    {
        if (tokens.Length == 2)
        {
            return IssueCommand(new DisembarkArmyCommand(State.ActiveNationId, tokens[1], null, null));
        }

        // Bug #594 rework R1: int.TryParse accepts int.MinValue, and that negative coordinate then reaches
        // LandingTile.ChebyshevDistance, where Math.Abs(int.MinValue) throws OverflowException out of Submit.
        // A landing tile is a non-negative map index, so refuse a negative coordinate here, at the parser
        // boundary, and print the usage line instead. A positive off-map tile is left to the engine's own
        // distance and passability gates, which reject it cleanly (and no non-negative pair can overflow the
        // subtraction).
        if (tokens.Length != 4
            || !int.TryParse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)
            || x < 0
            || y < 0)
        {
            return new[] { "Usage: disembark-army <army> [<x> <y>]" };
        }

        return IssueCommand(new DisembarkArmyCommand(State.ActiveNationId, tokens[1], x, y));
    }

    private IReadOnlyList<string> HandleBuyFleetSupply(string[] tokens)
    {
        const string usage = "Usage: buy-fleet-supply <fleet> <city> <tons> | buy-fleet-supply <fleet> fleet|army <id> <tons>";
        if (tokens.Length == 4
            && int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tons))
        {
            return IssueCommand(new BuyFleetSupplyCommand(State.ActiveNationId, tokens[1], tokens[2], null, tons));
        }

        if (tokens.Length == 5
            && int.TryParse(tokens[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var providerTons))
        {
            return tokens[2] switch
            {
                "fleet" => IssueCommand(new BuyFleetSupplyCommand(State.ActiveNationId, tokens[1], null, tokens[3], providerTons)),
                "army" => IssueCommand(new BuyFleetSupplyCommand(State.ActiveNationId, tokens[1], null, null, providerTons, tokens[3])),
                _ => new[] { usage },
            };
        }

        return new[] { usage };
    }

    private IReadOnlyList<string> HandleFleetTransfer(string[] tokens)
    {
        if (tokens.Length != 6
            || !int.TryParse(tokens[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ships)
            || !int.TryParse(tokens[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var supplyTons)
            || !int.TryParse(tokens[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var money))
        {
            return new[] { "Usage: fleet-transfer <from-fleet> <to-fleet> <ships> <supply-tons> <money>" };
        }

        return IssueCommand(
            new FleetToFleetTransferCommand(State.ActiveNationId, tokens[1], tokens[2], ships, supplyTons, money));
    }

    /// <summary>
    /// <c>save &lt;path&gt;</c> — <c>docs/tasks/T95.md</c> (#467), Done-when 1: writes the current game
    /// through <see cref="SaveManager.WriteFile"/>. Never gated by <see cref="IsWatchModeActive"/>: saving
    /// is not a game order (nothing about it is rejected the way <see cref="IssueCommand"/>'s own mutating
    /// commands are), so it works in watch mode, mid-hotseat, or after the CLI's own <c>--seat</c> nation
    /// has fallen, exactly like <c>status</c>/<c>news</c>/<c>help</c> do.
    /// </summary>
    /// <remarks>
    /// <strong>Rework round 1, B1 (the user's decision, 2026-09-28): refused while a post-battle peace
    /// treaty offer is pending.</strong> <see cref="_pendingPeaceTreatyOffers"/> has no counterpart in
    /// <see cref="Model.SaveGame"/> or <see cref="Model.GameState"/> (see <see cref="ResumeFrom"/>'s own
    /// remarks), so a save taken while one is awaiting an answer would resume with the dialog silently
    /// gone — the war continuing as if the offer had never been raised, a different game from the one that
    /// was saved (the independent reviewer's own probe on PR #481: the uninterrupted session's own
    /// <c>peace-yes</c> writes the honourable peace and its cooldown; the resumed one answers into a war
    /// that never had an offer to accept). Persisting the offer needs a <see cref="Model.SaveGame"/>/
    /// <see cref="Model.GameState"/> change outside this task's Owns, so the fix is here instead: refuse
    /// the save outright, for every pending offer regardless of which seat it addresses (a hotseat game
    /// can have more than one <see cref="_pendingPeaceTreatyOffers"/> entry at once), so no save can ever
    /// capture the lost state. The Godot Save button gets this refusal for free — it renders through
    /// <c>MainGameScreen</c>'s own <c>_saveConfirmationLabel</c>, exactly like a successful save's own
    /// confirmation.
    /// </remarks>
    private IReadOnlyList<string> HandleSave(string trimmedLine)
    {
        var path = PathArgument(trimmedLine);
        if (path is null)
        {
            return new[] { "Usage: save <path>" };
        }

        try
        {
            if (!TryBuildSaveGame(out var save, out var refusal))
                return new[] { refusal };

            SaveManager.WriteFile(path, save);
        }
        catch (SaveWriteException ex)
        {
            return new[] { $"Could not save to '{path}': {ex.Message}" };
        }

        return new[] { $"Saved to '{path}'." };
    }

    /// <summary>
    /// <c>load &lt;path&gt;</c> — <c>docs/tasks/T95.md</c> (#467), Done-when 2: resumes a previously saved
    /// game into this same session, through <see cref="ResumeFrom"/>. Also never gated by
    /// <see cref="IsWatchModeActive"/>, for the same reason <see cref="HandleSave"/> is not — a session
    /// stuck in watch mode (or one whose <c>--seat</c> nation has fallen) is exactly the case a player
    /// most wants to be able to resume a different save from.
    /// </summary>
    /// <remarks>
    /// Done-when 5: a missing file, a malformed save, and a save for a different world or ruleset are all
    /// <see cref="GameDataException"/> (<see cref="SaveManager.LoadFile"/>'s own documented exception
    /// surface — a missing file surfaces as <see cref="Serialization.MalformedGameDataException"/>, "the
    /// file could not be read"), so one catch covers all three: the session's own <see cref="State"/> and
    /// every other field are left exactly as they were (nothing here runs before the catch can still
    /// throw), and the session keeps running.
    /// </remarks>
    private IReadOnlyList<string> HandleLoad(string trimmedLine)
    {
        var path = PathArgument(trimmedLine);
        if (path is null)
        {
            return new[] { "Usage: load <path>" };
        }

        SaveGame save;
        try
        {
            save = SaveManager.LoadFile(path, World, Ruleset);
        }
        catch (GameDataException ex)
        {
            return new[] { $"Could not load '{path}': {ex.Message}" };
        }

        if (save.StrategistObserver is not null)
            return new[] { "Open this Strategist checkpoint from Load Game in the desktop game." };

        ResumeFrom(save);
        return new[]
        {
            $"Loaded '{path}': {save.Label} (turn {State.Calendar.TurnIndex}). "
            + $"Active seat: {NationDisplay(State.ActiveNationId)}.",
        };
    }

    /// <summary>
    /// The current game as a <see cref="SaveGame"/> — <see cref="HandleSave"/>'s own builder, and the one
    /// place a save's <see cref="SaveGame.Id"/>/<see cref="SaveGame.Label"/> are chosen. Both are
    /// deterministic (the scenario id and the calendar's own turn index), never <c>DateTime.Now</c> or
    /// <c>Guid.NewGuid</c> — see this task's PR for why a wall-clock label was not needed here.
    /// </summary>
    private SaveGame BuildSaveGame(StrategistObserverCheckpoint? observer) => new(
        SchemaVersion: GameDataSchema.CurrentVersion,
        Id: $"{Scenario.Id}-turn-{State.Calendar.TurnIndex}",
        Label: $"{Scenario.Id}, turn {State.Calendar.TurnIndex}",
        ScenarioId: State.ScenarioId,
        WorldId: State.WorldId,
        RulesetId: State.RulesetId,
        State: State,
        Battle: _battle?.ToSaved(),
        FirstEndNewsOwed: _pendingNewsBaseline is { } baseline
            ? CountNewsAppendedSince(baseline, State.NewsLog.Slots)
            : null,
        ArmyTravelTargets: ArmyTravelTargets.Count == 0 ? null : ArmyTravelTargets,
        RetreatSupplyPlans: RetreatSupplyPlans.Count == 0 ? null : RetreatSupplyPlans,
        NationRallyPoints: NationRallyPoints.Count == 0 ? null : NationRallyPoints,
        FleetRallyOrders: FleetRallyOrders.Count == 0 ? null : FleetRallyOrders,
        EmbeddedWorld: EmbeddedWorld,
        EmbeddedScenario: EmbeddedScenario,
        StrategistObserver: observer);

    /// <summary>
    /// Everything after <paramref name="trimmedLine"/>'s first space, or <see langword="null"/> if there
    /// is none or it is empty — a file path, unlike every other command's arguments, can itself contain
    /// spaces, so this reads the rest of the line raw rather than reusing <see cref="Submit"/>'s own
    /// whitespace-split <c>tokens</c> array (which would silently mangle a path like <c>C:\a b\save.json</c>).
    /// </summary>
    private static string? PathArgument(string trimmedLine)
    {
        var spaceIndex = trimmedLine.IndexOf(' ');
        if (spaceIndex < 0)
        {
            return null;
        }

        var path = trimmedLine[(spaceIndex + 1)..].Trim();
        return path.Length == 0 ? null : path;
    }
}
