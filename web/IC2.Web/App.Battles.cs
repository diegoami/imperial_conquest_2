using IC2.Engine.Ai;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using Microsoft.AspNetCore.Components;

namespace IC2.Web;

public partial class App
{
    private CampaignAction? _campaignAction;
    private string? _actionLabel;
    private SessionOutput? _latestActionOutput;
    private readonly HashSet<string> _shownAiSeats = new(StringComparer.Ordinal);
    private readonly WebBattleHistory _battleHistory = new();
    private TacticalPresentationSnapshot? _battleSnapshot;
    private TacticalBattleReport? _battleResult;
    private string? _battleId;
    private string? _battleMessage;
    private int _selectedBattleSlot = -1;
    private bool _battleBusy;
    private bool _focusBattle;
    private bool _restoreMapFocus;
    private bool _showingAiProgress;
    private ElementReference _battleOverlay;

    private bool BattleVisible => _battleSnapshot is not null || _battleResult is not null || PlayingBattle;
    private bool BattleOverlayVisible => BattleVisible && !_showingAiProgress;
    private bool CampaignInert => _saveMenu || BattleOverlayVisible;

    private void ResetBattleFlow()
    {
        ResetBattlePlayback();
        _campaignAction = null;
        _actionLabel = null;
        _latestActionOutput = null;
        _shownAiSeats.Clear();
        _battleHistory.Reset();
        _battleSnapshot = null;
        _battleResult = null;
        _battleId = null;
        _battleMessage = null;
        _selectedBattleSlot = -1;
        _battleBusy = false;
        _focusBattle = false;
        _restoreMapFocus = false;
        _showingAiProgress = false;
        _playingNation = null;
        _skipProgress = false;
        _turnInProgress = false;
    }

    private void ViewActiveBattleSeat(TacticalBattleView? view)
    {
        if (view is null || _session is not { } session) return;
        var acting = view.SideToMove == 0 ? view.AttackerNationId : view.DefenderNationId;
        if (session.State.NationById(acting)?.Control == SeatControl.Human)
            HumanNation = acting;
        else if (session.State.NationById(view.DefenderNationId)?.Control == SeatControl.Human)
            HumanNation = view.DefenderNationId;
        else if (session.State.NationById(view.AttackerNationId)?.Control == SeatControl.Human)
            HumanNation = view.AttackerNationId;
    }

    private async Task<bool> OpenStartingBattle()
    {
        var session = _session!;
        if (session.OpenTacticalBattle is null)
            return false;
        ViewActiveBattleSeat(session.OpenTacticalBattle);
        _turnInProgress = true;
        _actionLabel = "Campaign opening";
        var action = _campaignAction = new CampaignAction(session);
        _latestActionOutput = action.Submit("battle show");
        await PlayCues(action, _latestActionOutput);
        foreach (var seat in action.Events.OfType<AiTurnDecided>())
            _shownAiSeats.Add(seat.NationId);
        await PlayBattleFrames(_latestActionOutput.TacticalTimeline);
        UpdateTacticalDisplay(_latestActionOutput);
        return true;
    }

    private async Task RouteCampaignOutput(SessionOutput output)
    {
        var action = _campaignAction;
        _latestActionOutput = output;
        ViewActiveBattleSeat(output.OpenBattleView);
        if (action is not null)
            await PlayCues(action, output);
        await PlayBattleFrames(FramesBeforeResult(output), output.TacticalRewound);
        if (!ReferenceEquals(action, _campaignAction))
            return;
        if (_turnInProgress)
            await ShowAiProgress(_campaignAction!);
        UpdateTacticalDisplay(output);
        CompleteCampaignAction();
    }

    private async Task ShowAiProgress(CampaignAction action)
    {
        if (_mapTurnDelay == 0)
            return;
        try
        {
            var aiSeats = action.Events.OfType<AiTurnDecided>().Select(item => item.NationId)
                .Where(seat => action.Before.NationById(seat)?.Control == SeatControl.Ai);
            foreach (var seat in aiSeats)
            {
                if (!_shownAiSeats.Add(seat) || _skipProgress)
                    continue;
                _showingAiProgress = true;
                _playingNation = NationName(seat);
                StateHasChanged();
                await Task.Delay(_mapTurnDelay);
            }
        }
        finally
        {
            _focusBattle |= _showingAiProgress && BattleVisible;
            _showingAiProgress = false;
        }
    }

    private void UpdateTacticalDisplay(SessionOutput output)
    {
        var hadBoard = _battleSnapshot is not null;
        var hadResult = _battleResult is not null;
        _battleHistory.Apply(output, NationName);
        _battleResult = output.EndedBattleReport;
        if (output.OpenBattleView is { } view)
        {
            var frame = output.TacticalTimeline.LastOrDefault(candidate => candidate.After.View == view);
            if (frame is not null)
            {
                if (_battleId != frame.BattleId || output.TacticalRewound)
                    _selectedBattleSlot = -1;
                _battleSnapshot = frame.After;
                _battleId = frame.BattleId;
            }
            if (_battleSnapshot?.View != view)
                throw new InvalidOperationException("The tactical session did not supply the current battle snapshot.");
        }
        else
        {
            _battleSnapshot = null;
            _battleId = null;
        }
        _focusBattle |= (!hadBoard && _battleSnapshot is not null) || hadResult != (_battleResult is not null);
    }

    private async Task SubmitBattleOrder(Func<GameSession, SessionOutput> submit)
    {
        if (_battleBusy || _saveBusy || _saveMenu || PlayingBattle || _campaignAction is not { } action)
            return;
        _battleBusy = true;
        try
        {
            var output = action.Submit(submit);
            _battleMessage = output.Lines.SkipWhile(line => !line.StartsWith("> ", StringComparison.Ordinal))
                .Skip(1).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));
            await RouteCampaignOutput(output);
        }
        finally
        {
            _battleBusy = false;
        }
    }

    private async Task ContinueAfterBattle()
    {
        if (_battleBusy || _battleResult is null)
            return;
        if (_session!.BattleResultAwaitingAcknowledgement)
        {
            await SubmitBattleOrder(session => session.AcknowledgeBattleResult());
            return;
        }
        _battleResult = null;
        _focusBattle = BattleVisible;
        var queued = _queuedBattleOpening;
        _queuedBattleOpening = [];
        await PlayBattleFrames(queued);
        CompleteCampaignAction();
    }

    private void CompleteCampaignAction()
    {
        if (BattleVisible || _campaignAction is not { } action)
            return;
        var session = _session!;
        var output = _latestActionOutput!;
        var completedLap = _turnInProgress;
        if (completedLap || action.Events.Count > 0)
            AddReport(TurnReport.Build(session, HumanNation, action, _actionLabel!));
        if (!session.IsGameOver && session.State.NationById(session.State.ActiveNationId)?.Control == SeatControl.Human)
        {
            if (HumanNation != session.State.ActiveNationId)
            {
                HumanNation = session.State.ActiveNationId;
                _selected = null;
                _inspected = null;
                _inspectingNation = null;
                _diplomacyConfirmation = null;
                _answeredOfferTurn = -1;
                _moveMaximum = 0;
            }
            if (completedLap)
            {
                _turnStartForces = TurnStartForces(session.State);
                _turnStartTreasury = CurrentTreasury;
                _writeAutoOnDraw = true;
            }
        }
        _message = output.GameOver ? string.Join('\n', output.Lines) : string.Empty;
        _restoreMapFocus = _battleMessage is not null;
        _battleMessage = null;
        _campaignAction = null;
        _actionLabel = null;
        _latestActionOutput = null;
        _shownAiSeats.Clear();
        _battleHistory.Reset();
        ResetBattlePlayback();
        _playingNation = null;
        _turnInProgress = false;
        _skipProgress = false;
        RefreshSelection();
    }
}
