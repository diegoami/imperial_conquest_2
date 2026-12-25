using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Experiments;

namespace IC2.Web;

public partial class App
{
    private const string DemoScenario = "classical-mediterranean";
    // The four excluded nations peaked below 50 cities in the tactical benchmark.
    private static readonly (string Nation, ulong Seed)[] DemoOpenings =
    [
        ("armenia", 2002), ("bithynia", 2002), ("carthage", 2009), ("celtiberia", 2009),
        ("galatia", 2008), ("greece", 2006), ("macedonia", 2009), ("media", 2010),
        ("ptolemaic", 2003), ("rome", 2010), ("seleucid", 2002), ("thracia", 2001),
    ];
    private CancellationTokenSource? _demoPlayback;
    private bool _startDemoOnDraw;
    private int _demoTacticalBattles;
    private bool DemoActive => _session?.ObserverStrategistNationId is not null;

    private async Task StartDemo()
    {
        if (_starting || _session is not null)
            return;

        _starting = true;
        try
        {
            var campaign = Campaigns.Single(entry => entry.Id == DemoScenario);
            var opening = await LoadOpening(campaign);
            var (nation, seed) = DemoOpenings[Random.Shared.Next(DemoOpenings.Length)];
            var scenario = opening.Scenario with
            {
                Seats = ValueList.From(opening.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
            };
            var session = new GameSession(opening.World, opening.Ruleset, scenario, seedOverride: seed)
            {
                ObserverTacticalBattles = true,
            };
            ObserverStrategist.Attach(session, nation);
            HumanNation = nation;
            AttachSession(session);
            session.StrategicUndoEnabled = false;
            _demoTacticalBattles = 0;
            _selected = null;
            _startDemoOnDraw = true;
            _message = string.Empty;
        }
        catch (Exception error)
        {
            _message = $"Could not start the Strategist demo. {error.Message}";
        }
        finally
        {
            _starting = false;
        }
    }

    private void ToggleDemo()
    {
        if (_demoPlayback is not null)
            PauseDemo();
        else if (_session is { IsGameOver: false } session && DemoActive)
        {
            _demoPlayback = new CancellationTokenSource();
            _ = PlayDemo(session, _demoPlayback);
        }
    }

    private void PauseDemo()
    {
        var playback = _demoPlayback;
        _demoPlayback = null;
        playback?.Cancel();
    }

    private async Task PlayDemo(GameSession session, CancellationTokenSource playback)
    {
        try
        {
            while (!session.IsGameOver)
            {
                await Task.Delay(350, playback.Token);
                var round = session.State.Calendar.TurnIndex;
                do
                {
                    var before = session.State;
                    var output = session.Submit("observer-step");
                    _demoTacticalBattles += output.ObserverBattles.Count;
                    if (!session.IsGameOver && session.State.Calendar == before.Calendar &&
                        session.State.ActiveSeatIndex == before.ActiveSeatIndex)
                        throw new InvalidOperationException("The campaign could not advance to the next turn.");
                    // Yield between seats so the browser can paint and respond to Pause or Play a campaign.
                    await Task.Delay(1, playback.Token);
                }
                while (!session.IsGameOver && session.State.Calendar.TurnIndex == round);
                _message = session.ObserverStrategistEnding ?? string.Empty;
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (playback.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            _message = $"The Strategist demo paused. {error.Message}";
        }
        finally
        {
            if (ReferenceEquals(_demoPlayback, playback))
            {
                _demoPlayback = null;
                StateHasChanged();
            }
            playback.Dispose();
        }
    }
}
