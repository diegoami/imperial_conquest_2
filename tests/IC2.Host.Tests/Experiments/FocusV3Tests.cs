using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Model;
using IC2.Experiments;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class FocusV3Tests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Forecasts_are_deterministic_and_finish_on_either_side(bool attack)
    {
        var match = new TacticalArena.Match("development", 220702, "mixed", "archer", 75);
        var game = TacticalArena.Prepare(match);
        var original = new ComputerGeneral();
        var focus = new FocusV3();
        TacticalArena.Result Fight() => TacticalArena.PlayTactical(match, game,
            attack ? focus : original, attack ? original : focus, 400);

        var result = Fight();
        Assert.NotEqual("watchdog", result.Outcome);
        Assert.Equal(result, Fight());
    }

    private sealed class CountDraws : IBattleDraws
    {
        public int Count { get; private set; }
        public int Random(int n)
        {
            Count++;
            return n / 3;
        }
    }

    [Fact]
    public void Battle_sight_hides_enemy_values_and_preserves_countable_shots()
    {
        var game = TacticalArena.Prepare(new("development", 220701, "mixed", "mixed", 100));
        var context = TacticalContext.From(Runner.Resolve("classical-mediterranean").Ruleset);
        var board = TacticalCopyIn.Start(game, game.Armies[0].Id, game.Armies[1].Id, context, new CountDraws()).Battle;
        TacticalBattleState Variant(int n) => board with
        {
            Slots = ValueList.From(board.Slots.Select((u, i) => board.SideOf(i) == board.SideToMove
                ? u with { Morale = 60 + n }
                : u with { Quality = n, Morale = 10 * n, Moves = n, Shots = 3 })),
        };

        var real = Variant(1);
        var view = BattleSight.Estimate(real);
        Assert.Equal(view, BattleSight.Estimate(Variant(6)));
        Assert.Empty(view.Log);
        foreach (var i in Enumerable.Range(0, real.Slots.Count).Where(i => real.Slots[i].IsLive))
        {
            var own = board.SideOf(i) == board.SideToMove;
            Assert.Equal(own ? real.Slots[i].Quality : 6, view.Slots[i].Quality);
            Assert.Equal(own ? 63 : 80, view.Slots[i].Morale);
            Assert.Equal(real.Slots[i].Shots, view.Slots[i].Shots);
            Assert.Equal(own ? 61 : 10, real.Slots[i].Morale);
        }
        Assert.Equal(31, BattleSight.OwnMorale(0));
        Assert.Equal(71, BattleSight.OwnMorale(100));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Hypothetical_attacks_and_replies_cannot_spend_real_draws_or_emit_frames(bool v3, bool reports)
    {
        var game = TacticalArena.Prepare(new("development", 220701, "mixed", "mixed", 100));
        var context = TacticalContext.From(Runner.Resolve("classical-mediterranean").Ruleset);
        var draws = new CountDraws();
        var state = TacticalCopyIn.Start(game, game.Armies[0].Id, game.Armies[1].Id, context, draws).Battle;
        ITacticalGeneral focus = v3 ? new FocusV3(reports) : new ImprovedComputerGeneral(reports);
        var observed = new List<TacticalBattleState>();
        var events = new List<TacticalEvent>();
        context.Observer = (snapshot, evidence, _) =>
        {
            observed.Add(snapshot);
            if (evidence != null) events.Add(evidence);
        };
        var exchanged = false;
        while (!state.IsOver && state.Counter < 80)
        {
            observed.Clear();
            events.Clear();
            var before = draws.Count;
            var played = state.Placed ? focus.Move(state, context, draws) : focus.Place(state, context, draws);
            Assert.Equal(draws.Count - before, played.Log.Skip(state.Log.Count).OfType<TacticalDrawEvent>().Count());
            Assert.Equal(played.Log.Skip(state.Log.Count)
                .Where(e => e is not (TacticalDrawEvent or TacticalPromotionEvent)), events);
            Assert.All(observed, frame =>
            {
                Assert.Equal(state.SideToMove, frame.SideToMove);
                Assert.Equal(state.Counter, frame.Counter);
                Assert.Equal(state.ComputerControlled, frame.ComputerControlled);
            });
            exchanged |= draws.Count > before;
            state = TacticalHalfRound.End(played, context, draws);
        }
        Assert.True(exchanged);
        Assert.True(state.IsOver);
    }
}
