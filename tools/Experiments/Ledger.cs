using IC2.Engine.Ai;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Strength;
using IC2.Engine.Victory;

namespace IC2.Experiments;

/// <summary>One battle, as both the engine's events and the host's events name it.</summary>
public readonly record struct Fight(string Attacker, string Defender, string Winner, bool Siege);

/// <summary>
/// Scores a running game for one nation from its states alone. It never asks the player anything, and a win is the engine's own
/// verdict (<see cref="VictoryEvaluator"/>) for that nation together with every city on the map.
/// </summary>
public sealed class Ledger
{
    private readonly string _seat;
    private readonly bool _external;
    private readonly Ruleset _ruleset;
    private readonly Scenario _scenario;
    private readonly int _startCities;
    private readonly int _startRound;
    private readonly SortedDictionary<string, int> _refusals = new(StringComparer.Ordinal);
    private GameState _state;
    private GameState _roundStart;
    private Peak _peak;
    private Battles _battles = new(0, 0, 0, 0, 0, 0);
    private int _gained;
    private int _lost;
    private int _accepted;
    private int _nationTurns;
    private int _idleRounds;
    private int? _seatLostInRound;

    public Ledger(string seat, GameState opening, Ruleset ruleset, Scenario scenario, bool external)
    {
        (_seat, _state, _roundStart, _ruleset, _scenario, _external) = (seat, opening, opening, ruleset, scenario, external);
        _startCities = Cities(opening);
        _startRound = opening.Calendar.TurnIndex;
        _peak = new Peak(_startCities, 0);
        Rows.Add(Row());
    }

    public List<RoundRow> Rows { get; } = [];

    public int Round => _state.Calendar.TurnIndex - _startRound;

    public bool SeatLost => _seatLostInRound is not null;

    public VictoryOutcome Verdict => VictoryEvaluator.Evaluate(_state, _ruleset, _scenario);

    public void Orders(int accepted, int refused, string code)
    {
        _accepted += accepted;
        if (refused > 0)
        {
            _refusals[code] = _refusals.GetValueOrDefault(code) + refused;
        }
    }

    /// <summary>Takes the state after an order or a nation's turn.</summary>
    public void Step(GameState after, IEnumerable<Fight> fights, int nationTurns)
    {
        _nationTurns += nationTurns;
        foreach (var city in after.Cities)
        {
            var before = _state.CityById(city.Id)?.Owner;
            if (before != city.Owner)
            {
                _gained += city.Owner == _seat ? 1 : 0;
                _lost += before == _seat ? 1 : 0;
            }
        }

        foreach (var fight in fights)
        {
            var won = fight.Winner == _seat;
            _battles = (fight.Siege, fight.Attacker == _seat, fight.Defender == _seat) switch
            {
                (false, true, _) or (false, _, true) => won ? _battles with { FieldWon = _battles.FieldWon + 1 } : _battles with { FieldLost = _battles.FieldLost + 1 },
                (true, true, _) => won ? _battles with { SiegesWon = _battles.SiegesWon + 1 } : _battles with { SiegesFailed = _battles.SiegesFailed + 1 },
                (true, _, true) => won ? _battles with { CitiesDefended = _battles.CitiesDefended + 1 } : _battles with { CitiesLostToSiege = _battles.CitiesLostToSiege + 1 },
                _ => _battles,
            };
        }

        _state = after;
        if (Cities(after) > _peak.Cities)
        {
            _peak = new Peak(Cities(after), Round);
        }

        // A deposed leader loses an external seat while the nation lives on under the AI.
        if (_seatLostInRound is null
            && (after.NationById(_seat) is not { Eliminated: false } nation || (_external && nation.Control != SeatControl.Human)))
        {
            _seatLostInRound = Round;
        }
    }

    /// <summary>Closes a round: adds its row and notes whether the whole round changed nothing of substance.</summary>
    public RoundRow EndRound()
    {
        _idleRounds += AiSubstantiveState.AreEquivalent(_roundStart, _state) ? 1 : 0;
        _roundStart = _state;
        var row = Row();
        Rows.Add(row);
        return row;
    }

    public Result Finish(string termination)
    {
        var verdict = Verdict;
        var total = _state.Cities.Count;
        var ending = verdict.Status switch { VictoryStatus.Won => "won", VictoryStatus.Expired => "expired", _ => "undecided" };
        // The last year deposes a seat that still stands. That is the end of time, not a lost seat.
        var outcome = verdict.Status == VictoryStatus.Won && verdict.WinningNationId == _seat && Cities(_state) == total ? "won"
            : SeatLost && !(verdict.Status == VictoryStatus.Expired && _seatLostInRound == Round) ? "seat-lost"
            : verdict.Status == VictoryStatus.Won ? "other-won"
            : verdict.Status == VictoryStatus.Expired ? "expired"
            : _idleRounds > 0 ? "stalled"
            : "incomplete";
        return new Result(
            outcome, termination, ending, verdict.WinningNationId, Round, _nationTurns, _seatLostInRound, total, _startCities, Cities(_state),
            _peak, _gained, _lost, Opponents(), _accepted, _refusals.Values.Sum(), _refusals, _battles, _idleRounds, GameStateHash.Compute(_state));
    }

    private int Cities(GameState state) => state.Cities.Count(city => city.Owner == _seat);

    private int Opponents() => _state.Nations.Count(nation => nation.Id != _seat && !nation.Eliminated);

    private RoundRow Row()
    {
        var nation = _state.NationById(_seat);
        var armies = _state.Armies.Where(army => army.Nation == _seat).ToArray();
        return new RoundRow(
            Round, _nationTurns, _state.Calendar.YearBc, _state.Calendar.SeasonIndex, _state.Calendar.Week, Cities(_state), _peak.Cities, _gained, _lost,
            nation?.Treasury ?? 0, nation?.Unity ?? 0, nation?.TaxRatePercent ?? 0, armies.Length, armies.Sum(army => army.TotalTroops),
            armies.Sum(army => ArmyPower.Compute(army.Units, army.Morale, _ruleset)), _state.Fleets.Count(fleet => fleet.Nation == _seat),
            nation?.RecruitmentSlots.Sum(slot => slot.Troops) ?? 0, _accepted, _refusals.Values.Sum(), Opponents(),
            new SortedDictionary<string, int>(_state.Cities.GroupBy(city => city.Owner).ToDictionary(group => group.Key, group => group.Count()), StringComparer.Ordinal),
            GameStateHash.Compute(_state));
    }
}
