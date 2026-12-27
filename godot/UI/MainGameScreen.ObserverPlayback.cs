using Godot;
using IC2.Engine.Battle;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Presentation;
using IC2.Slice.Screens;

namespace IC2.Slice.UI;

public partial class MainGameScreen
{
    public ObserverDemo? Demo { get; init; }
    private sealed record ObserverEncounter(ObserverBattleReplay? Tactical, BattleResult? Quick, GameState Campaign);
    public HBoxContainer ObserverViewControls { get; private set; } = null!;
    public Button ObserverWatchButton { get; private set; } = null!;
    public Button ObserverSkipButton { get; private set; } = null!;
    public OptionButton ObserverSpeedChoice { get; private set; } = null!;
    private HBoxContainer _computerRules = null!;
    private OptionButton _computerMode = null!;
    private CheckBox _repeatTurn = null!;
    public OptionButton ObserverBattleChoice { get; private set; } = null!;
    public CheckBox ObserverFollowChoice { get; private set; } = null!;
    public bool ObserverPresentationPaused => _observerManuallyPaused;
    public int ObserverTacticalPresentations { get; private set; }
    private double ObserverSpeed => ObserverLoopActive ? 0.5 : SettingsScreen.Current.ObserverSpeedPercent / 100.0;
    private bool _observerManuallyPaused = true, _observerConfigured, _openingObserverOverlay, _skippingObserverPresentation;
    private bool _observerFollowCurrentRoute;
    private Control? _observerAutomaticOverlay;
    private double _observerReportHold;
    private readonly Dictionary<string, ObserverBattleReplay> _observerCurrentBattles = new(StringComparer.Ordinal);
    private readonly Queue<ObserverEncounter> _observerEncounterQueue = new();
    private readonly List<ObserverEncounter> _observerLatestEncounters = new();
    private bool IsAutomaticObserverOverlay => ActiveOverlay is not null && ReferenceEquals(ActiveOverlay, _observerAutomaticOverlay);

    public bool ObserverWatches(string nation) => Demo is not null ? nation == Demo.Nation
        : ObserverLoopActive ? nation == ObserverLoopNation
        : SettingsScreen.Current.WatchedNationsFor(Session.World.Id) is { } selected ? selected.Contains(nation)
        : Session.ObserverStrategistNationId is not { } strategist || nation == strategist;

    private void BuildObserverPlaybackControls(VBoxContainer root)
    {
        ObserverViewControls = new HBoxContainer { Name = "ObserverViewControls", Visible = Session.IsObserverMode };
        ObserverViewControls.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        ObserverWatchButton = UiKit.MakeButton("Watch civilizations…", OpenObserverWatchChooser);
        QolCommandIcons.Apply(ObserverWatchButton, "watch", "Watch civilizations");
        ObserverViewControls.AddChild(ObserverWatchButton);
        ObserverViewControls.AddChild(UiKit.MakeLabel("Speed", AppTheme.Note, UiKit.TextColor));
        ObserverSpeedChoice = ObserverPlaybackControls.SpeedChoice();
        ObserverViewControls.AddChild(ObserverSpeedChoice);
        ObserverFollowChoice = new CheckBox { Text = "Follow moves", ButtonPressed = SettingsScreen.Current.ObserverFollowMoves };
        ObserverFollowChoice.Toggled += on => SettingsScreen.Commit(SettingsScreen.Current with { ObserverFollowMoves = on });
        ObserverViewControls.AddChild(ObserverFollowChoice);
        ObserverBattleChoice = new OptionButton { Name = "ObserverBattlePolicy" };
        ObserverBattleChoice.AddItem("Battles: quick results");
        var strategist = Session.ObserverStrategistNationId is not null;
        ObserverBattleChoice.AddItem(strategist ? "Original Computer General" : "Battles: tactical");
        if (strategist) ObserverBattleChoice.AddItem("Improved Computer General");
        ObserverBattleChoice.TooltipText = "Strategist battles only. Quick results switches its planning to v2.";
        ObserverBattleChoice.ItemSelected += index =>
        {
            if (!CanEditObserverSelection) return;
            Session.ObserverTacticalBattles = index != 0;
            if (strategist && index != 0) Session.StrategistImprovedGeneral = index == 2;
            SettingsScreen.Commit(SettingsScreen.Current with
            {
                ObserverTacticalBattles = Session.ObserverTacticalBattles,
                StrategistImprovedGeneral = Session.StrategistImprovedGeneral,
            });
        };
        ObserverBattleChoice.Visible = strategist;
        ObserverViewControls.AddChild(ObserverBattleChoice);
        _computerRules = new HBoxContainer { Visible = Session.IsObserverMode };
        _computerMode = new OptionButton { Name = "ComputerBattles" };
        _computerMode.AddItem("Computer vs computer: formula (original)");
        _computerMode.AddItem(Demo is null ? "Computer vs computer: map" : "Computer vs computer: map (historical)");
        _computerMode.ItemSelected += index =>
        {
            if (CanEditObserverSelection)
                SettingsScreen.Commit(SettingsScreen.Current with { ObserverComputerBattlesOnMap = index == 1 });
        };
        _repeatTurn = new CheckBox { Text = "Repeat interrupted AI turn (original)", Visible = strategist };
        _repeatTurn.Toggled += on =>
        {
            if (CanEditObserverSelection)
                SettingsScreen.Commit(SettingsScreen.Current with { ObserverRepeatTurn = on });
        };
        _computerRules.AddChild(_computerMode);
        _computerRules.AddChild(_repeatTurn);
        root.AddChild(_computerRules);
        ObserverSkipButton = UiKit.MakeButton("Skip current activity", SkipObserverActivity);
        QolCommandIcons.Apply(ObserverSkipButton, "skip", "Skip current activity");
        ObserverViewControls.AddChild(ObserverSkipButton);
        ObserverLoopChoice = new CheckBox { Name = "ObserverLoop", Text = "Continuous loop",
            TooltipText = "Watch a random civilization, switch if eliminated, and start a fresh campaign after game end." };
        ObserverLoopChoice.Toggled += SetObserverLoop;
        ObserverViewControls.AddChild(ObserverLoopChoice);
        root.AddChild(ObserverViewControls);
    }

    private bool CanEditObserverSelection => Demo is null && Session.IsObserverMode && !ObserverPlayback.IsRunning
        && !StrategicTravel.IsActive && ActiveOverlay is null && _observerEncounterQueue.Count == 0;

    private void ConfigureObserverPlayback()
    {
        if (_observerConfigured) return;
        _observerConfigured = true;
        _observerManuallyPaused = true;
        ObserverPlayback.Pause();
        Session.CaptureObserverBattle = (a, b) => ObserverWatches(a) || ObserverWatches(b);
        if (Demo is not null) return;
        Session.ObserverTacticalBattles = SettingsScreen.Current.ObserverTacticalBattles;
        Session.StrategistImprovedGeneral = SettingsScreen.Current.StrategistImprovedGeneral;
        Session.ComputerBattles = SettingsScreen.Current.ObserverComputerBattlesOnMap ? ComputerBattleMode.Map : ComputerBattleMode.Formula;
        Session.RepeatInterruptedTurn = SettingsScreen.Current.ObserverRepeatTurn;
    }

    private void RefreshObserverPlaybackControls()
    {
        if (!ObserverPlayback.IsRunning && ObserverPlayback.StopAtTurn is { } finished
            && Session.State.Calendar.TurnIndex >= finished && !StrategicTravel.IsActive && ActiveOverlay is null)
            ObserverPlayback.Pause();
        ObserverWatchButton.Disabled = !CanEditObserverSelection || ObserverLoopActive;
        ObserverBattleChoice.Disabled = !CanEditObserverSelection || ObserverRecordingDirectory is not null;
        _computerMode.Disabled = _repeatTurn.Disabled = ObserverBattleChoice.Disabled;
        _computerMode.Select(Session.ComputerBattles == ComputerBattleMode.Map ? 1 : 0);
        _repeatTurn.SetPressedNoSignal(Session.RepeatInterruptedTurn == true);
        ObserverBattleChoice.Select(!Session.ObserverTacticalBattles ? 0
            : Session.ObserverStrategistNationId is not null && Session.StrategistImprovedGeneral ? 2 : 1);
        ObserverFollowChoice.Disabled = ObserverLoopActive;
        ObserverFollowChoice.SetPressedNoSignal(ObserverLoopActive || SettingsScreen.Current.ObserverFollowMoves);
        ObserverSpeedChoice.Disabled = ObserverLoopActive;
        ObserverPlaybackControls.Synchronize(ObserverSpeedChoice);
        if (ObserverLoopActive)
            for (var i = 0; i < ObserverSpeedChoice.ItemCount; i++)
                if (ObserverSpeedChoice.GetItemId(i) == 50) ObserverSpeedChoice.Select(i);
        var watched = Session.State.Nations.Count(n => ObserverWatches(n.Id));
        QolCommandIcons.Apply(ObserverWatchButton, "watch", $"Watch civilizations ({watched})");
        if (QolCommandIcons.IsIllustrated(ObserverWatchButton.Icon)) ObserverWatchButton.Text = watched.ToString();
        ObserverSkipButton.Disabled = !StrategicTravel.IsActive && !IsAutomaticObserverOverlay;
        ObserverPlayButton.Disabled = Session.IsGameOver || ObserverPlayback.IsRunning && !_observerManuallyPaused;
        ObserverPauseButton.Disabled = _observerManuallyPaused || !ObserverPlayback.IsRunning && !StrategicTravel.IsActive
            && !IsAutomaticObserverOverlay && !(ObserverLoopActive && ContinuousObserverPolicy.Ending(Session) is not null);
        ObserverTakeControlButton.Disabled = Session.IsGameOver || !CanEditObserverSelection || _observerNationIds.Count == 0;
    }

    private void OpenObserverWatchChooser()
    {
        if (!CanEditObserverSelection) return;
        var dialog = new ObserverWatchDialog { Nations = Session.State.Nations,
            Selected = SettingsScreen.Current.WatchedNationsFor(Session.World.Id) };
        dialog.Confirmed += selected =>
        {
            SettingsScreen.Commit(SettingsScreen.Current.WithWatchedNations(Session.World.Id, selected));
            CloseOverlay(dialog);
            if (selected is { Count: 1 }) SetViewedNation(selected[0]);
            RefreshObserverControls();
        };
        dialog.Cancelled += () => CloseOverlay(dialog);
        ShowOverlay(dialog);
    }

    public void ToggleObserverPlayback()
    {
        if (_observerManuallyPaused) ObserverPlay(); else ObserverPause();
    }

    private void ObserverRouteStarted(StrategicTravelObservation route)
    {
        _observerFollowCurrentRoute = Session.IsObserverMode && ObserverWatches(route.OwnerId);
        if (_observerFollowCurrentRoute && ObserverRecordingDirectory is not null)
            GD.Print("OBSERVER_ROUTE " + System.Text.Json.JsonSerializer.Serialize(new {
                nationId = route.OwnerId, entityId = route.EntityId, turn = Session.State.Calendar.TurnIndex,
                frame = Godot.Engine.GetProcessFrames() }));
        if (_observerFollowCurrentRoute && (ObserverLoopActive || SettingsScreen.Current.ObserverFollowMoves))
        {
            if (ObserverLoopActive) _mapView.FocusOnCapital(route.Origin.X, route.Origin.Y);
            else _mapView.CentreOnTile(route.Origin.X, route.Origin.Y);
        }
    }

    private void ObserverCellEntered(string id, GridPoint cell)
    {
        if (Session.IsObserverMode && _observerFollowCurrentRoute && (ObserverLoopActive || SettingsScreen.Current.ObserverFollowMoves))
            _mapView.CentreOnTile(cell.X, cell.Y);
    }

    private void PrepareObserverPresentation(SessionOutput output)
    {
        _observerCurrentBattles.Clear();
        if (!Session.IsObserverMode) return;
        foreach (var replay in output.ObserverBattles) _observerCurrentBattles["observer:" + replay.BattleId] = replay;
        if (output.StrategicTimeline.Steps.Count == 0 && (Session.ObserverTacticalBattles || Session.ComputerBattles == ComputerBattleMode.Map))
        {
            foreach (var replay in output.ObserverBattles.Where(r => r.Frames.Count > 0))
                _observerEncounterQueue.Enqueue(new(replay, null, replay.AtAttack));
            foreach (var report in output.Battles.Where(b => ObserverWatches(b.AttackerNationId) || ObserverWatches(b.DefenderNationId)))
                _observerEncounterQueue.Enqueue(new(null, report, Session.State));
            ShowNextObserverEncounter();
        }
    }

    private IEnumerable<ObserverEncounter> Encounters(SessionOutput output)
    {
        if (output.StrategicTimeline.Steps.Count == 0)
        {
            foreach (var replay in output.ObserverBattles) yield return new(replay, null, replay.AtAttack);
            foreach (var report in output.Battles) yield return new(null, report, Session.State);
            yield break;
        }
        foreach (var step in output.StrategicTimeline.Steps)
        {
            if (_observerCurrentBattles.TryGetValue(step.Identity, out var tactical))
                yield return new(tactical, null, tactical.AtAttack);
            foreach (var quick in step.Events.OfType<BattleResolved>()) yield return new(null, quick.Result, step.Before);
        }
    }

    private void RememberObserverEncounters(SessionOutput output)
    {
        var encounters = Encounters(output).ToArray();
        if (encounters.Length == 0) return;
        _observerLatestEncounters.Clear(); _observerLatestEncounters.AddRange(encounters);
    }

    private void ObserverBoundaryCompleted(StrategicTravelStep step)
    {
        if (!Session.IsObserverMode || _closing || _skippingObserverPresentation) return;
        if (_observerCurrentBattles.TryGetValue(step.Identity, out var replay) && replay.Frames.Count > 0)
            _observerEncounterQueue.Enqueue(new(replay, null, replay.AtAttack));
        if (Session.ObserverTacticalBattles)
            foreach (var item in step.Events.OfType<BattleResolved>())
                if (ObserverWatches(item.Result.AttackerNationId) || ObserverWatches(item.Result.DefenderNationId))
                    _observerEncounterQueue.Enqueue(new(null, item.Result, step.Before));
        ShowNextObserverEncounter();
    }

    private void ShowNextObserverEncounter()
    {
        if (ActiveOverlay is not null || _observerEncounterQueue.Count == 0 || _closing) return;
        var next = _observerEncounterQueue.Dequeue();
        StrategicTravel.Paused = true;
        Control screen;
        if (next.Tactical is { } replay)
        {
            ObserverTacticalPresentations++;
            var board = new TacticalBattleScreen { Session = Session, RepositoryRoot = RepositoryRoot,
                InitialView = replay.Frames[0].Before.View, InitialTimeline = replay.Frames, ObserverReplay = replay,
                ObserverPerspectiveSide = ObserverWatches(replay.Frames[0].Before.View.AttackerNationId) ? 0 : 1,
                ObserverPaused = () => _observerManuallyPaused, ObserverRate = () => ObserverSpeed };
            var audio = new Audio.TacticalPlaybackAudio(Session.Ruleset, () => SettingsScreen.SoundEnabled && !_skippingObserverPresentation, _soundPlayer.PlayTactical);
            board.ExchangeEntered += audio.ExchangeEntered;
            board.ObserverPauseRequested += ToggleObserverPlayback;
            board.ObserverSkipRequested += () => SkipObserverBattle(board);
            board.ObserverReplayFinished += () =>
            {
                if (!_skippingObserverPresentation)
                    _soundPlayer.Play(Audio.SoundCues.ForEvents(replay.Events, replay.After));
                CloseObserverEncounter(board);
            };
            screen = board;
        }
        else
        {
            var result = new BattleResultScreen { Session = Session, Result = BattleResultViewModel.FromResult(next.Quick!) };
            result.Closed += () => CloseObserverEncounter(result);
            screen = result;
        }
        _observerAutomaticOverlay = screen;
        _observerReportHold = 0;
        _openingObserverOverlay = true;
        try { ShowOverlay(screen); }
        finally { _openingObserverOverlay = false; }
    }

    private void CloseObserverEncounter(Control screen)
    {
        if (_closing || !ReferenceEquals(_observerAutomaticOverlay, screen)) return;
        CloseOverlay(screen); _observerAutomaticOverlay = null;
        ShowNextObserverEncounter();
        if (_observerAutomaticOverlay is null) StrategicTravel.Paused = false;
    }

    private void SkipObserverBattle(TacticalBattleScreen board)
    {
        _skippingObserverPresentation = true;
        try { _soundPlayer.ClearTactical("observer-skip"); board.FinishObserverReplay(); }
        finally { _skippingObserverPresentation = false; }
    }

    public void SkipObserverActivity()
    {
        if (!Session.IsObserverMode) return;
        _skippingObserverPresentation = true;
        try
        {
            _soundPlayer.ClearTactical("observer-skip"); _observerEncounterQueue.Clear();
            if (_observerAutomaticOverlay is TacticalBattleScreen board) board.FinishObserverReplay();
            else if (_observerAutomaticOverlay is { } report) CloseObserverEncounter(report);
            StrategicTravel.Paused = false; StrategicTravel.Skip();
        }
        finally { _skippingObserverPresentation = false; }
        RefreshObserverControls();
    }

    private void AdvanceObserverPresentation(double delta)
    {
        if (!Session.IsObserverMode || !IsAutomaticObserverOverlay || _observerManuallyPaused) return;
        if (_observerAutomaticOverlay is TacticalBattleScreen) return;
        _observerReportHold += delta * ObserverSpeed;
        if (_observerReportHold >= 1.5) CloseObserverEncounter(_observerAutomaticOverlay!);
    }

    private IReadOnlyList<DomainEvent> FilterObserverBattleAudio(IReadOnlyList<DomainEvent> events)
    {
        if (!Session.IsObserverMode || Session.LastObserverBattles.Count == 0) return events;
        var deferred = new HashSet<DomainEvent>(ReferenceEqualityComparer.Instance);
        foreach (var replay in Session.LastObserverBattles) foreach (var item in replay.Events) deferred.Add(item);
        return events.Where(item => !deferred.Contains(item)).ToArray();
    }

    private void ShowObserverHistory()
    {
        var remaining = new Queue<ObserverEncounter>(_observerLatestEncounters);
        void Next()
        {
            if (!remaining.TryDequeue(out var encounter) || _closing) return;
            if (encounter.Tactical is { } tactical)
            {
                var screen = new BattleEndedScreen { Model = BattleEndedViewModel.FromReport(tactical.Report, tactical.After, Session.Ruleset) };
                screen.Closed += () => { CloseOverlay(screen); Next(); };
                ShowOverlay(screen);
            }
            else
            {
                var screen = new BattleResultScreen { Session = Session, Result = BattleResultViewModel.FromResult(encounter.Quick!) };
                screen.Closed += () => { CloseOverlay(screen); Next(); };
                ShowOverlay(screen);
            }
        }
        Next();
    }

    private void CancelObserverPresentation()
    {
        Session.CaptureObserverBattle = null; _observerCurrentBattles.Clear(); _observerEncounterQueue.Clear();
        _observerAutomaticOverlay = null; _soundPlayer?.ClearTactical("observer-closed");
    }
}
