using System.Text.Json;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Model;
using IC2.Engine.Victory;

namespace IC2.Engine.Presentation;

public sealed partial class GameSession
{
    public sealed record StrategistOrderResult(CommandResult? Command, IReadOnlyList<string> Lines);
    /// <summary>The Strategist's seat loss and the figures recorded when it happened.</summary>
    public sealed record StrategistFall(SeatFall Seat, int Round, int Unity, int DebtLimit);

    public sealed record ObserverStrategistDriver(Action<Func<string, StrategistOrderResult>> Play, Func<JsonElement>? SavePlanner);

    private readonly Dictionary<string, ObserverStrategistDriver> _observerStrategistTurns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StrategistFall> _observerStrategistFalls = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, StrategistFall> ObserverStrategistFalls => _observerStrategistFalls;
    private CampaignPair? _observerCampaignPair;
    private bool _issuingStrategistOrder;
    public string? ObserverStrategistNationId { get; private set; }
    public string? ObserverShowcaseId { get; set; }
    public string? ObserverStrategistEnding { get; private set; }
    public StrategistFall? ObserverStrategistFall => ObserverStrategistNationId is { } id ? _observerStrategistFalls.GetValueOrDefault(id) : null;
    private void ResetObserverStrategists()
    {
        ObserverStrategistNationId = null;
        ObserverShowcaseId = null;
        ObserverStrategistEnding = null;
        _observerStrategistFalls.Clear();
        _observerStrategistTurns.Clear();
    }

    /// <summary>Assign an observer seat to a local strategy using the same seat rules as the benchmark.</summary>
    public void SetObserverStrategist(string nationId, Action<Func<string, StrategistOrderResult>> play, Func<JsonElement>? savePlanner = null)
    {
        ArgumentNullException.ThrowIfNull(play);
        if (!IsObserverMode || HumanBattles != HumanBattleMode.Instant
            || _observerStrategistTurns.ContainsKey(nationId)
            || (_observerCampaignPair is { } pair ? !pair.Includes(nationId) : _observerStrategistTurns.Count > 0))
            throw new InvalidOperationException("An advanced computer player needs a fresh observer session with automatic battles.");
        if (Scenario.Seats.All(seat => seat.Nation != nationId) ||
            State.NationById(nationId) is not { Eliminated: false, IsBarbarian: false })
            throw new ArgumentException("Choose a playable strategist nation.", nameof(nationId));
        ObserverStrategistNationId ??= nationId;
        _observerStrategistTurns.Add(nationId, new ObserverStrategistDriver(play, savePlanner));
        // The benchmark lets the strategy issue the same orders as a human seat.
        State = State with { Nations = ValueList.From(State.Nations.Select(n =>
            n.Id == nationId ? n with { Control = SeatControl.Human } : n)) };
    }

    internal bool IsProgrammedObserverSeat(string nationId) => _observerStrategistTurns.ContainsKey(nationId);

    /// <summary>An automated session that stays in observer mode even with a programmed seat.</summary>
    public bool IsObserverMode => _isWatchMode
        && !State.Nations.Any(n => n.Control == SeatControl.Human && !n.Eliminated && !_observerStrategistTurns.ContainsKey(n.Id));

    private IReadOnlyList<string> HandleObserve()
    {
        if (_battle is not null || _lap is not null)
            return ["Finish the tactical battle before entering observer mode."];
        if (_pendingPeaceTreatyOffers.Count > 0 || State.PendingOffer is not null)
            return ["Resolve pending offers before entering observer mode."];
        if (IsObserverMode) return ["Observer mode is already active."];
        ClearStrategicUndo();
        State = State with { Nations = ValueList.From(State.Nations.Select(n => n with { Control = SeatControl.Ai })) };
        _humanSeatNationId = null;
        _isWatchMode = true;
        _seatLost = false;
        _pendingPrelude = null;
        _pendingNewsBaseline = null;
        return ["Observer mode: all nations are computer controlled. Observation starts paused."];
    }

    private IReadOnlyList<string> HandleObserverStep()
    {
        if (!IsObserverMode) return ["Observer stepping requires an all-AI observer campaign."];
        var lines = new List<string>();
        var before = State;
        int? strategistOrders = null;
        var nation = State.ActiveNationId;
        if (_observerStrategistTurns.TryGetValue(nation, out var play) && State.NationById(nation)?.Control == SeatControl.Human)
        {
            DepositActiveHumanSeatIfItShouldFallAtTurnStart(lines);
            if (State.NationById(State.ActiveNationId)?.Control == SeatControl.Human)
            {
                lines.Add($"Advanced computer player: {NationDisplay(State.ActiveNationId)}.");
                var accepted = 0;
                play.Play(line =>
                {
                    if (_gameOver || State.ActiveNationId != nation ||
                        State.NationById(State.ActiveNationId) is not { Eliminated: false, Control: SeatControl.Human })
                        return new StrategistOrderResult(null, ["No further strategist orders are available."]);
                    if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() is
                        null or "end" or "observer-step" or "observe" or "take-control" or "save" or "load" or "quit" or "undo")
                        return new StrategistOrderResult(null, ["The strategist can only submit orders within its turn."]);
                    _issuingStrategistOrder = true;
                    LastOrderResult = null;
                    try
                    {
                        var output = SubmitCore(line, strategistOrder: true);
                        lines.AddRange(output.Lines);
                        if (LastOrderResult is { IsAccepted: true }) accepted++;
                        return new StrategistOrderResult(LastOrderResult, output.Lines);
                    }
                    finally { _issuingStrategistOrder = false; }
                });
                strategistOrders = accepted;
                _pendingPeaceTreatyOffers.Remove(State.ActiveNationId);
                if (AnnounceGameOverIfNoHumanSeatRemains(lines))
                {
                    FinishObserverStrategistIfDecided(lines);
                    return lines;
                }
            }
        }
        PlaySeatTurn(lines, new AiLap(State.ActiveNationId, new HashSet<string>(StringComparer.Ordinal), null, null), strategistOrders);
        FinishObserverStrategistIfDecided(lines);
        if (State.Calendar.TurnIndex != before.Calendar.TurnIndex)
            AppendRoundFooter(lines, before.NewsLog.Slots);
        return lines;
    }

    private void FinishObserverStrategistIfDecided(List<string> lines)
    {
        if (ObserverStrategistNationId is not { } id) return;
        var outcome = VictoryEvaluator.Evaluate(State, Ruleset, Scenario);
        ObserverStrategistEnding = outcome switch
        {
            { Status: VictoryStatus.Won, WinningNationId: { } winner } when _observerStrategistTurns.ContainsKey(winner) && !_observerStrategistFalls.ContainsKey(winner)
                => $"{NationDisplay(id)} wins as the Strategist.",
            { Status: VictoryStatus.Won, WinningNationId: { } winner }
                => $"{NationDisplay(winner)} wins the campaign.",
            _ when outcome.Status == VictoryStatus.Expired || State.Calendar.YearBc <= Ruleset.Victory.HardEndYearBc
                => "The campaign reached its time limit.",
            _ when Scenario.TurnLimit is { } limit && State.Calendar.TurnIndex >= limit
                => "The campaign reached its turn limit.",
            _ when !State.Nations.Any(nation => IsProgrammedObserverSeat(nation.Id)
                && nation is { Control: SeatControl.Human, Eliminated: false })
                => ObserverStrategistFall?.Seat switch
                {
                    { Reason: SeatFallReason.Unpaid }
                        => $"The Strategist was deposed by the unpaid army of {NationDisplay(id)}.",
                    { Reason: SeatFallReason.Unpopularity }
                        => $"The Strategist was overthrown for low unity in {NationDisplay(id)}.",
                    { Reason: SeatFallReason.Conquered, ConquerorNationId: { } conqueror }
                        => $"{NationDisplay(id)} was conquered by {NationDisplay(conqueror)}.",
                    { Reason: SeatFallReason.Conquered }
                        => $"{NationDisplay(id)} was eliminated.",
                    _ => $"The Strategist lost control of {NationDisplay(id)}.",
                },
            _ => null,
        };
        if (ObserverStrategistEnding is not { } ending) return;
        _gameOver = true;
        lines.Add(ending);
    }

    private IReadOnlyList<string> HandleTakeControl(string[] tokens)
    {
        if (!IsObserverMode) return ["Take control is available only in observer mode."];
        if (tokens.Length != 2 || State.NationById(tokens[1]) is not { Eliminated: false } nation
            || nation.Id == Scenario.Barbarians?.NationId)
            return ["Choose a surviving playable nation to control."];
        ClearStrategicUndo();
        State = State with { Nations = ValueList.From(State.Nations.Select(n => n with {
            Control = n.Id == nation.Id ? SeatControl.Human : SeatControl.Ai })) };
        ResetObserverStrategists();
        _humanSeatNationId = nation.Id;
        _isWatchMode = false;
        _seatLost = false;
        _pendingNewsBaseline = State.NewsLog.Slots;
        var lines = new List<string> { $"Taking control of {nation.Name} at its next turn." };
        if (AdvanceToHumanSeat() is { } advance) lines.AddRange(advance);
        return lines;
    }
}
