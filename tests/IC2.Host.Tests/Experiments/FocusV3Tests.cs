using IC2.Engine.Battle.Tactical;
using IC2.Engine.Battle.Tactical.General;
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
    public void Hypothetical_attacks_and_replies_cannot_spend_real_draws_or_emit_frames()
    {
        var game = TacticalArena.Prepare(new("development", 220701, "mixed", "mixed", 100));
        var context = TacticalContext.From(Runner.Resolve("classical-mediterranean").Ruleset);
        var draws = new CountDraws();
        var state = TacticalCopyIn.Start(game, game.Armies[0].Id, game.Armies[1].Id, context, draws).Battle;
        var focus = new FocusV3();
        var observed = new List<TacticalBattleState>();
        context.Observer = (snapshot, _, _) => observed.Add(snapshot);
        var exchanged = false;
        while (!state.IsOver && state.Counter < 80)
        {
            observed.Clear();
            var before = draws.Count;
            var played = state.Placed ? focus.Move(state, context, draws) : focus.Place(state, context, draws);
            Assert.Equal(draws.Count - before, played.Log.Skip(state.Log.Count).OfType<TacticalDrawEvent>().Count());
            Assert.All(observed, frame =>
            {
                Assert.Equal(state.SideToMove, frame.SideToMove);
                Assert.Equal(state.Counter, frame.Counter);
                Assert.Equal(state.ComputerControlled, frame.ComputerControlled);
                Assert.True(frame.Log.Take(state.Log.Count).SequenceEqual(state.Log));
            });
            exchanged |= draws.Count > before;
            state = TacticalHalfRound.End(played, context, draws);
        }
        Assert.True(exchanged);
        Assert.True(state.IsOver);
    }
}
