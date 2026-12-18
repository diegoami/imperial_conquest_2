using System.Reflection;
using IC2.Engine.Core;
using IC2.Engine.Presentation;
using IC2.Engine.Tests.Movement;
using IC2.Web;
using Xunit;

namespace IC2.Engine.Tests.Presentation;

public sealed class WebCampaignActionTests
{
    [Fact]
    public void Interrupted_turn_keeps_its_original_state_and_every_submission_in_order()
    {
        var session = TacticalSessionTestbed.ToySession(HumanBattleMode.Tactical, armies: TacticalSessionTestbed.WeakAttacker());
        var baseline = session.State;
        var published = new List<IReadOnlyList<DomainEvent>>();
        session.EventsPublished += published.Add;
        var turn = new CampaignAction(session);

        var war = turn.Submit("declare-war south");
        var opened = turn.Submit("end");
        Assert.NotNull(opened.OpenBattleView);
        Assert.NotEmpty(opened.TacticalTimeline);
        Assert.Equal("south", session.State.ActiveNationId);
        var closed = turn.Submit("battle surrender yes");
        Assert.NotNull(closed.EndedBattleReport);
        Assert.Null(closed.OpenBattleView);
        Assert.Equal("north", session.State.ActiveNationId);

        Assert.Same(baseline, turn.Before);
        Assert.True(published.Count(batch => batch.Count > 0) > 1);
        Assert.Equal(published.SelectMany(batch => batch), turn.Events);
        Assert.Equal(new[] { war, opened, closed }.SelectMany(output => output.StrategicTimeline.Steps), turn.Steps);

        // A leaked capture writes into a detached list, so checking turn.Events cannot detect it.
        var eventField = typeof(GameSession).GetField(nameof(GameSession.EventsPublished), BindingFlags.Instance | BindingFlags.NonPublic);
        var handlers = Assert.IsType<Action<IReadOnlyList<DomainEvent>>>(eventField!.GetValue(session));
        Action<IReadOnlyList<DomainEvent>> observer = published.Add;
        Assert.Equal(observer, Assert.Single(handlers.GetInvocationList()));
    }

    [Fact]
    public void Replacement_session_has_its_own_capture_even_when_step_ids_repeat()
    {
        var first = new CampaignAction(StrategicTravelObservationTests.Session());
        var second = new CampaignAction(StrategicTravelObservationTests.Session());
        var one = first.Submit("move a 2 0");
        var two = second.Submit("move a 4 0");

        Assert.Equal(one.StrategicTimeline.BatchId, two.StrategicTimeline.BatchId);
        Assert.Equal(one.StrategicTimeline.Steps[0].StepId, two.StrategicTimeline.Steps[0].StepId);
        Assert.Equal(2, first.Steps[^1].After.ArmyById("a")!.X);
        Assert.Equal(4, second.Steps[^1].After.ArmyById("a")!.X);
        Assert.NotEqual(first.Events[0], second.Events[0]);
    }
}
