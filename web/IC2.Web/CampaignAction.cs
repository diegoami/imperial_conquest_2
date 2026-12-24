using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;

namespace IC2.Web;

/// <summary>Collects the ordered report inputs for one campaign action, including its continuations.</summary>
internal sealed class CampaignAction(GameSession session)
{
    private readonly List<DomainEvent> _events = [];
    private readonly List<StrategicTravelStep> _steps = [];

    public GameState Before { get; } = session.State;
    public IReadOnlyList<DomainEvent> Events => _events;
    /// <summary>The events of the most recent <see cref="Submit"/> call alone, which is what its sound cues cover.</summary>
    public IReadOnlyList<DomainEvent> Latest { get; private set; } = [];
    public IReadOnlyList<StrategicTravelStep> Steps => _steps;

    public SessionOutput Submit(string command) => Submit(game => game.Submit(command));

    public SessionOutput Submit(Func<GameSession, SessionOutput> submit)
    {
        var events = new List<DomainEvent>();
        session.EventsPublished += events.AddRange;
        try
        {
            var output = submit(session);
            _events.AddRange(events);
            Latest = events;
            _steps.AddRange(output.StrategicTimeline.Steps);
            return output;
        }
        finally
        {
            session.EventsPublished -= events.AddRange;
        }
    }
}
