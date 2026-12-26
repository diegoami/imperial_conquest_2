using Microsoft.AspNetCore.Components;
using System.Net.Http.Json;
using IC2.Engine.Core;
using Microsoft.JSInterop;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Experiments;

namespace IC2.Web;

public partial class App
{
    private const string DemoScenario = "classical-mediterranean";
    private sealed record DemoOpening(string Nation, ulong Seed, int Round, string FinalStateHash);
    private DemoOpening[] _demoOpenings = [];
    private DemoOpening _demo = default!;
    private string? _demoFinalHash;

    private bool _playerReports;

    private async Task ChangeReports(ChangeEventArgs args)
    {
        PauseDemo();
        await JS.InvokeVoidAsync("ic2.openDemo", _demo.Nation, args.Value);
    }

    private async Task ChangeDemo(ChangeEventArgs args)
    {
        PauseDemo();
        await JS.InvokeVoidAsync("ic2.openDemo", args.Value);
    }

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
            _demoOpenings = await Http.GetFromJsonAsync<DemoOpening[]>("data/strategist-demos.json")
                ?? throw new InvalidOperationException("The demo catalog is unavailable.");
            var requested = await JS.InvokeAsync<string?>("ic2.demoNation");
            _demo = _demoOpenings.FirstOrDefault(d => d.Nation == requested) ?? _demoOpenings.First();
            _demoFinalHash = null;
            var nation = _demo.Nation;
            var scenario = opening.Scenario with
            {
                Seats = ValueList.From(opening.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
            };
            var session = new GameSession(opening.World, opening.Ruleset, scenario, seedOverride: _demo.Seed)
            {
                ObserverTacticalBattles = true,
            };
            _playerReports = await JS.InvokeAsync<bool>("ic2.playerReports");
            ObserverStrategist.Attach(session, nation, playerReports: _playerReports);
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
                if (session.IsGameOver)
                    _demoFinalHash = GameStateHash.Compute(session.State);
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
