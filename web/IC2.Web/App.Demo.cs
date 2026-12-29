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
    private sealed record DemoOpening(string Nation, ulong Seed, int Round, string? FinalStateHash);
    private DemoOpening[] _demoOpenings = [];
    private DemoOpening _demo = default!;
    private string? _demoFinalHash;

    private static readonly int[] DemoBattleSpeeds = [25, 50, 100, 200, 400, 800];
    private int _demoBattlePercent = 100;
    private int _demoDelay = 1500;
    private string? _demoArmyNation;
    private bool _playerReports;
    private bool _campaignOnly;
    private string _demoComputers = "showcase";
    private bool _demoRepeat;
    private bool _showBattles;
    private bool _demoBattlePaused;
    private IC2.Slice.Screens.BattleDisplay? _demoDisplay;

    private async Task SetShowBattles(bool show)
    {
        _showBattles = show;
        await JS.InvokeVoidAsync("ic2.setShowBattles", show);
    }

    private async Task WatchBattle(GameSession session, ObserverBattleReplay battle)
    {
        ResetBattlePlayback();
        _demoBattlePaused = false;
        _battleId = battle.BattleId;
        _demoDisplay = IC2.Slice.Screens.BattleDisplay.For(battle.Frames[0].Before.View,
            battle.AtAttack, session.Ruleset, session.World);
        try
        {
            await PlayBattleFrames(battle.Frames);
        }
        finally
        {
            _demoDisplay = null;
            _demoBattlePaused = false;
            _restoreMapFocus = true;
        }
    }

    private string DemoReplayLink => $"?demo={HumanNation}&information={(_campaignOnly ? "campaign" : _playerReports ? "player" : "full")}" +
        $"&computer-battles={_demoComputers}&repeat-turn={(_demoRepeat ? "on" : "off")}" + (_showBattles ? "&show-battles=on" : "");
    private async Task ChangeRules(string mode, bool repeat)
    {
        PauseDemo();
        await JS.InvokeVoidAsync("ic2.openDemo", _demo.Nation, null, mode, repeat ? "on" : "off");
    }

    private async Task SaveDemoPace() =>
        await JS.InvokeVoidAsync("ic2.saveDemoPace", _demoDelay, _demoBattlePercent);

    private async Task AdjustDelay(int direction)
    {
        _demoDelay = _demoDelay == 350 && direction > 0 ? 500 : Math.Clamp(_demoDelay + direction * 500, 350, 30000);
        await SaveDemoPace();
    }

    private async Task LocateArmy(int x, int y) => await JS.InvokeVoidAsync("ic2Map.locateArmy", _canvas, x, y);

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
            _playerReports = await JS.InvokeAsync<bool>("ic2.playerReports");
            _campaignOnly = await JS.InvokeAsync<bool>("ic2.campaignOnly");
            var catalog = _campaignOnly ? "strategist-campaign" : _playerReports ? "strategist-demos" : "strategist-historical";
            _demoOpenings = await Http.GetFromJsonAsync<DemoOpening[]>($"data/{catalog}.json")
                ?? throw new InvalidOperationException("The demo catalog is unavailable.");
            var requested = await JS.InvokeAsync<string?>("ic2.demoNation");
            _demo = _demoOpenings.FirstOrDefault(d => d.Nation == requested) ?? _demoOpenings.First();
            _demoFinalHash = null;
            _demoArmyNation = null;
            var nation = _demo.Nation;
            var scenario = opening.Scenario with
            {
                Seats = ValueList.From(opening.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Ai })),
            };
            var rules = await JS.InvokeAsync<string[]>("ic2.demoRules");
            _showBattles = await JS.InvokeAsync<bool>("ic2.showBattles");
            var pace = await JS.InvokeAsync<int[]>("ic2.demoPace");
            if (pace[0] is >= 350 and <= 30000) _demoDelay = pace[0];
            if (DemoBattleSpeeds.Contains(pace[1])) _demoBattlePercent = pace[1];
            _demoComputers = rules[0];
            _demoRepeat = rules[1] == "on";
            var session = new GameSession(opening.World, opening.Ruleset, scenario, seedOverride: _demo.Seed)
            {
                ObserverTacticalBattles = true,
                CaptureObserverBattle = (a, b) => _showBattles && (a == nation || b == nation),
                ComputerBattles = _demoComputers == "formula" ? ComputerBattleMode.Formula : ComputerBattleMode.Map,
                RepeatInterruptedTurn = _demoRepeat,
                LegacyMapPeace = _demoComputers == "showcase",
            };
            ObserverStrategist.Attach(session, nation, playerReports: _playerReports, campaignOnly: _campaignOnly);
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
                // Recheck the live setting so speeding up also shortens a long wait already in progress.
                var started = Environment.TickCount64;
                while (true)
                {
                    var remaining = _demoDelay - (Environment.TickCount64 - started);
                    if (remaining <= 0) break;
                    await Task.Delay((int)Math.Min(remaining, 100), playback.Token);
                }
                playback.Token.ThrowIfCancellationRequested();
                var round = session.State.Calendar.TurnIndex;
                do
                {
                    var before = session.State;
                    var output = session.Submit("observer-step");
                    _demoTacticalBattles += output.ObserverBattles.Count;
                    foreach (var battle in output.ObserverBattles)
                    {
                        if (_showBattles && battle.Frames.Count > 0)
                            await WatchBattle(session, battle);
                    }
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
