using IC2.Engine.Battle;
using IC2.Engine.Battle.Commands;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Core;
using IC2.Engine.Model;

namespace IC2.Engine.Presentation;

public enum ComputerBattleMode { Formula, Map }

/// <summary>Immutable display evidence for an already concluded observer encounter; never saved.</summary>
public sealed record ObserverBattleReplay(string BattleId, GameState AtAttack, GameState After,
    TacticalBattleReport Report, ValueList<TacticalBattleFrame> Frames, ValueList<DomainEvent> Events);

public sealed partial class GameSession
{
    /// <summary>Only the Strategist uses Focus v3 by default. Standard AI seats always use the original general.</summary>
    public bool StrategistImprovedGeneral { get; set; } = true;
    /// <summary>Policy for the improved Strategist seat only. Null selects legacy Focus v2.</summary>
    public ITacticalGeneral? StrategistTacticalPolicy { get; set; } = new FocusV3();
    // Product observers set this preference explicitly. Legacy headless watch stays instant.
    public bool ObserverTacticalBattles { get; set; }
    private ComputerBattleMode? _computerBattles;
    public ComputerBattleMode ComputerBattles
    {
        get => _computerBattles ?? (UsesAutomaticFieldBattles ? ComputerBattleMode.Map : ComputerBattleMode.Formula);
        set => _computerBattles = value;
    }
    // Historical replay only. The previous map path omitted the computer peace roll.
    public bool LegacyMapPeace { get; set; }
    public bool? RepeatInterruptedTurn { get; set; }
    public Func<string, string, bool>? CaptureObserverBattle { get; set; }
    /// <summary>A computation budget only: reaching it aborts the uncommitted seat, never decides a winner.</summary>
    public int ObserverAutomaticHalfRoundLimit { get; set; } = 1000;
    public ValueList<ObserverBattleReplay> LastObserverBattles { get; private set; } = ValueList<ObserverBattleReplay>.Empty;
    private readonly List<ObserverBattleReplay> _observerBattlesThisCall = new();
    private bool UsesAutomaticFieldBattles => HumanBattles == HumanBattleMode.ComputerGenerals
        || ObserverTacticalBattles && IsObserverMode;

    private sealed class ObserverBattleDispatch(GameSession owner, ICommandDispatch inner) : ICommandDispatch, IAiBattleInterruption
    {
        private (string Id, AttackArmyCommand Attack, GameState Before, TacticalBattleSession Battle)? _pending;
        public bool ArmyPhaseInterrupted => _pending.HasValue;
        public bool RetainPartialAiPass => owner.RepeatInterruptedTurn == true && owner.UsesAutomaticFieldBattles;

        public CommandResult Dispatch(GameState state, ICommand command) => Dispatch(state, command, NullEventSink.Instance);
        public CommandResult Dispatch(GameState state, ICommand command, IEventSink events)
        {
            if (command is not AttackArmyCommand attack
                || state.ArmyById(attack.AttackerArmyId) is not { } attacker
                || state.ArmyById(attack.TargetArmyId) is not { } defender
                || (state.NationById(attacker.Nation)?.Control == SeatControl.Human ||
                    state.NationById(defender.Nation)?.Control == SeatControl.Human
                    ? !owner.UsesAutomaticFieldBattles : owner.ComputerBattles == ComputerBattleMode.Formula)
                || AttackLegality.Check(state, owner.Ruleset, attack) is not null
                || !TacticalBattleSession.CanBeFought(state, attacker.Id, defender.Id, owner.Ruleset))
                return inner.Dispatch(state, command, events);

            var interrupt = RetainPartialAiPass && state.NationById(attacker.Nation)?.Control == SeatControl.Ai
                && state.NationById(defender.Nation)?.Control == SeatControl.Human;
            if (interrupt && ArmyPhaseInterrupted)
                return CommandResult.Accepted(state, command.Kind, ValueList<DomainEvent>.Empty);

            var identity = owner.NextTacticalBattleIdentity();
            var capture = false;
            try { capture = owner.CaptureObserverBattle?.Invoke(attacker.Nation, defender.Nation) == true; }
            catch { /* A failed view filter cannot change the simulation. */ }
            var strategistAttacks = owner.StrategistImprovedGeneral && owner.IsProgrammedObserverSeat(attacker.Nation)
                && state.NationById(attacker.Nation)?.Control == SeatControl.Human;
            var strategistDefends = owner.StrategistImprovedGeneral && owner.IsProgrammedObserverSeat(defender.Nation)
                && state.NationById(defender.Nation)?.Control == SeatControl.Human;
            var battle = TacticalBattleSession.Open(state, attacker.Id, defender.Id, owner.Ruleset, out var opened,
                identity, captureTimeline: capture, automaticHalfRoundLimit: Math.Max(1, owner.ObserverAutomaticHalfRoundLimit),
                bothComputerControlled: !owner.StrategistImprovedGeneral || owner.ObserverStrategistNationId is null,
                improvedObserverNation: strategistAttacks ? attacker.Nation : strategistDefends ? defender.Nation : null,
                bothObserverSides: strategistAttacks && strategistDefends,
                observerPolicy: owner.StrategistTacticalPolicy);
            if (interrupt)
            {
                _pending = (identity, attack, state, battle);
                return CommandResult.Accepted(opened, command.Kind, ValueList<DomainEvent>.Empty);
            }
            return Finish(identity, attack, state, battle, opened, events);
        }

        public CommandResult FinishPending(GameState afterFleets)
        {
            var pending = _pending!.Value;
            return Finish(pending.Id, pending.Attack, pending.Before, pending.Battle, afterFleets, NullEventSink.Instance);
        }

        private CommandResult Finish(string identity, AttackArmyCommand attack, GameState state,
            TacticalBattleSession battle, GameState opened, IEventSink events)
        {
            var done = battle.Conclude(opened, owner.Ruleset, world: owner.World, computerPeace: !owner.LegacyMapPeace);
            if (done.State is null || done.Report is null)
                throw new InvalidOperationException($"Observer battle could not conclude: {done.Rejection}");
            var evidence = ValueList.From(done.Events);
            foreach (var item in evidence) events.Publish(item);
            owner._observerBattlesThisCall.Add(new(identity, state, done.State, done.Report, battle.DrainTimeline(), evidence));
            owner._strategicTimeline.Battle(attack, state, done.State, completed: true, evidence, "observer:" + identity);
            return CommandResult.Accepted(done.State, attack.Kind, evidence);
        }
    }
}
