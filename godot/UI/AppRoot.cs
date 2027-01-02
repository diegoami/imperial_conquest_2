using IC2.Slice.Diagnostics;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using System;
using Godot;

namespace IC2.Slice.UI;

/// <summary>
/// The whole app's own screen host — <c>project.godot</c>'s <c>run/main_scene</c> as of this task.
/// Owns every screen swap itself (never <c>ChangeSceneToFile</c>) so an in-progress
/// <c>GameSession</c> is held in memory across menu round-trips (Settings, a dismissed Load) rather
/// than being destroyed by a full scene-tree replacement.
/// </summary>
public partial class AppRoot : Control
{
    /// <summary>The screen currently on display — exposed (rather than kept private) so
    /// <c>godot/Checks/ScreenshotTour.cs</c> (this task's own DoD/visual-sign-off driver) can navigate
    /// and inspect the real scene tree without simulating mouse events.</summary>
    public Control? CurrentScreen { get; private set; }

    /// <summary>Bug #919: what a confirmed (or unneeded-to-confirm) window close does. Defaults to
    /// quitting the tree; a headless check replaces it so it can observe the quit without ending its run.</summary>
    public Action? QuitAction { get; set; }

    public override void _Ready()
    {
        ObserverLaunchOptions launch;
        try { launch = GetTree().CurrentScene == this ? ObserverLaunchOptions.Parse(OS.GetCmdlineUserArgs()) : new(); }
        catch (ArgumentException ex) { GD.PushError(ex.Message); GetTree().Quit(2); return; }
        if (launch.RecordingDirectory is { } recording)
        {
            // A recording must never load/migrate/save the owner's preferences or original-asset choice.
            System.IO.Directory.CreateDirectory(recording);
            AppDiagnostics.DirectoryOverride = System.IO.Path.Combine(recording, "diagnostics");
            SettingsScreen.SettingsPath = null;
            SettingsScreen.Commit(new UserSettings { PackId = "authored", Fullscreen = false }, this);
            FitMovieViewport();
        }
        // Bug #919: the window's close button must not quit an open game unasked; the close request
        // arrives as NotificationWMCloseRequest and HandleCloseRequest decides.
        AppDiagnostics.Acquire();
        GetTree().AutoAcceptQuit = false;

        // #1293: the player's remembered settings, only when this is the running game; a check that
        // hosts an AppRoot keeps the defaults and never writes the player's file.
        if (GetTree().CurrentScene == this && launch.RecordingDirectory is null && !launch.VerifyDemo)
        {
            // The rename to "Open Imperial Conquest" moved user://; bring the old folder's saves and settings.
            var userData = OS.GetUserDataDir();
            UserDataMigration.Run(UserDataMigration.FormerDirectoryBeside(userData), userData);
            // #2162: the running game's saves live in Documents\Open Imperial Conquest\saves; bring the old
            // ones over once and stop opening the Load browser in the folder they came from. When that folder
            // cannot be written the saves stay under user:// (#2180).
            var documents = OS.GetSystemDir(OS.SystemDir.Documents);
            if (SaveLocations.UsePlayerFolder(documents))
            {
                var oldSaves = Path.Combine(userData, SaveLocations.SavesFolderName);
                var newSaves = SaveLocations.PlayerSaves(documents);
                SaveFolderMigration.Run(oldSaves, newSaves);
                // The marker says the copy finished; until then Load keeps opening where the saves still are.
                if (File.Exists(Path.Combine(newSaves, SaveFolderMigration.MarkerFileName)))
                {
                    RedirectRememberedFolder(oldSaves, newSaves);
                }
            }
            else
            {
                GD.PushWarning($"The saves folder under Documents ('{documents}') cannot be written; saves stay in user://saves.");
            }
            SettingsScreen.LoadAndApply(ProjectSettings.GlobalizePath("user://settings.json"), this);
        }
        if (launch.StopAfterRound is not null && OS.HasFeature("movie")) FitMovieViewport();

        if (GetTree().CurrentScene == this)
        {
            try
            {
                if (launch.LoadCheckpoint is { } path)
                {
                    var outcome = LoadGameModel.Open(path, GameDataContext.Repository, HumanBattleMode.Tactical, IC2.Experiments.ObserverStrategist.Resume);
                    if (outcome.Session is not { ObserverStrategistNationId: not null } session)
                        throw new ArgumentException(outcome.Message ?? "--observe-load requires a native Strategist checkpoint.");
                    ShowResumedGame(session, path, launch);
                    return;
                }
                if (launch.Observe)
                {
                    StartObserverCampaign(launch.Loop, launch.ScenarioId, launch.Seed, launch.RecordingDirectory,
                        launch.CompleteCampaign, launch.FollowNationId, launch.StrategistNationId,
                        demo: launch.DemoNation is { } id ? ObserverDemo.Load(id) : null, verifyDemo: launch.VerifyDemo, segment: launch);
                    return;
                }
            }
            catch (ArgumentException ex)
            {
                GD.PushError(ex.Message);
                GetTree().Quit(2);
                return;
            }
        }
        ShowMainMenu();
    }

    private void FitMovieViewport()
    {
        // Match the logical interface to the movie framebuffer after loading the window preferences.
        if (DisplayServer.GetName() == "headless") return;
        var movieSize = new Vector2I(1920, 1080);
        var window = GetWindow();
        window.ContentScaleSize = movieSize;
        window.ContentScaleFactor = 1;
        window.Size = movieSize;
    }

    private ulong? _lastObserverSeed;

    /// <summary>
    /// #2162: the Load browser's remembered folder still names the old <c>user://saves</c> folder after the
    /// move; point it at the new one when it does, so Load opens where the saves now are.
    /// </summary>
    private static void RedirectRememberedFolder(string oldSaves, string newSaves)
    {
        var preference = ProjectSettings.GlobalizePath("user://last-save-folder.txt");
        var remembered = LoadGameModel.ReadRecentFolder(preference);
        if (remembered is null || !IsInOrUnder(remembered, oldSaves))
        {
            return;
        }

        LoadGameModel.RememberRecentFolder(preference, newSaves);
    }

    private static bool IsInOrUnder(string folder, string root)
    {
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        return string.Equals(full, parent, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public void StartObserverCampaign(bool loop, string? scenarioId = null, ulong? seedOverride = null, string? recordingDirectory = null, bool completeCampaign = false, string? followNationId = null, string? strategistNationId = null, bool playerReports = false,
        ObserverDemo? demo = null, bool verifyDemo = false, bool playDemo = false, ObserverLaunchOptions? segment = null)
    {
        if (demo is not null)
        {
            scenarioId = "classical-mediterranean";
            seedOverride = demo.Seed;
            strategistNationId = demo.Nation;
            playerReports = demo.Entry.Start().Rules.PlayerReports;
        }
        var seed = seedOverride ?? (ulong)Random.Shared.NextInt64();
        if (seedOverride is null && seed == _lastObserverSeed) seed++;
        _lastObserverSeed = seed;
        var selection = new NewGameSelection { ObserverMode = true, ObserverStrategistNationId = strategistNationId };
        if (scenarioId is not null)
            selection.SelectedCard = RulesetPresets.CardForScenario(GameDataContext.Repository.Resolve(scenarioId));
        var session = GameSessionFactory.CreateSession(GameDataContext.Repository, selection, seed);
        if (followNationId is not null && session.Scenario.Seats.All(s => s.Nation != followNationId))
            throw new ArgumentException($"--observe-follow names '{followNationId}', which is not a seat of scenario '{session.Scenario.Id}'.");
        demo?.Configure(session);
        session.ObserverShowcaseId = demo?.Entry.Id;
        if (strategistNationId is not null)
        {
            var profile = demo?.Entry.Start().Profile;
            IC2.Experiments.ObserverStrategist.Attach(session, strategistNationId, playerReports: playerReports,
                preservation: profile?.Mode ?? IC2.Experiments.ArmyPreservation.Standard, tune: profile?.Tune,
                campaignOnly: demo?.Entry.Start().Rules.Information == "campaign");
        }
        if (demo is not null && verifyDemo)
        {
            GetTree().Quit(demo.Verify(session) ? 0 : 1);
            return;
        }
        var screen = new MainGameScreen { Session = session, Demo = demo, RepositoryRoot = GameDataContext.RepositoryRoot,
            AutoStartObserver = segment?.StopAfterRound is null ? demo is null || playDemo : segment.AutoPlaySegment,
            ObserverSegmentEnd = segment?.StopAfterRound, StartObserverLoop = loop, StartAtCapital = strategistNationId is not null, ObserverRecordingDirectory = recordingDirectory,
            ObserverPanelsAtStart = segment?.SidePanels, ObserverMinimapAtStart = segment?.MinimapLayers,
            ObserverViewpointSeed = recordingDirectory is null ? null : unchecked((int)seed ^ (int)(seed >> 32)),
            ObserverFollowNationId = followNationId ?? strategistNationId };
        WireObserverRestart(screen, playerReports);
        ConfigureSegment(screen, segment);
        if (completeCampaign) screen.ObserverCampaignFinished += ending => {
            GD.Print("OBSERVER_END " + System.Text.Json.JsonSerializer.Serialize(new {
                scenarioId=session.Scenario.Id, seed=seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ending, turn=session.State.Calendar.TurnIndex, yearBc=session.State.Calendar.YearBc,
                frame=Godot.Engine.GetProcessFrames() }));
            GetTree().Quit();
        };
        SwapTo(screen);
        GD.Print($"Observer launch: {session.Scenario.Id}, loop={loop}, seed={seed}.");
        if (recordingDirectory is not null)
            GD.Print("OBSERVER_CAMPAIGN " + System.Text.Json.JsonSerializer.Serialize(new {
                scenarioId = session.Scenario.Id, scenarioName = session.Scenario.Name, seed = seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
                computerBattles = session.ComputerBattles.ToString().ToLowerInvariant(),
                repeatTurn = session.RepeatInterruptedTurn == true, mapPeace = session.LegacyMapPeace ? "legacy" : "auto",
                frame = Godot.Engine.GetProcessFrames(), pack = SettingsScreen.SelectedPackId }));
    }

    private void WireObserverRestart(MainGameScreen screen, bool playerReports = false) => screen.ObserverRestartRequested +=
        () => Callable.From(() => StartObserverCampaign(true, screen.Session.Scenario.Id,
            recordingDirectory: screen.ObserverRecordingDirectory, strategistNationId: screen.Session.ObserverStrategistNationId, playerReports: playerReports)).CallDeferred();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut) AppDiagnostics.Mark(DiagnosticEvent.Focus, "lost");
        if (what == NotificationApplicationFocusIn) AppDiagnostics.Mark(DiagnosticEvent.Focus, "gained");
        if (what == NotificationWMCloseRequest)
        {
            HandleCloseRequest();
        }
    }

    /// <summary>Bug #919: with a game open, asks the same leave-game question File -> Close asks and quits
    /// only on Yes; on any other screen nothing is left to lose, so it quits at once.</summary>
    public void HandleCloseRequest()
    {
        if (CurrentScreen is LoadGameScreen load) load.Cancel();
        if (CurrentScreen is MainGameScreen game)
        {
            game.ConfirmQuit(Quit);
        }
        else
        {
            Quit();
        }
    }

    public override void _ExitTree() => AppDiagnostics.Release();

    private void Quit()
    {
        AppDiagnostics.Mark(DiagnosticEvent.Quit, "app");
        if (QuitAction is { } action)
        {
            action();
        }
        else
        {
            GetTree().Quit();
        }
    }

    public void ShowMainMenu()
    {
        var menu = new MainMenu();
        menu.NewGameRequested += ShowNewGameFlow;
        menu.PairRequested += StartPair;
        menu.ShowcaseRequested += (demo, paused) => StartObserverCampaign(false, demo: demo, playDemo: !paused);
        menu.LoadRequested += ShowLoadGame;
        menu.SettingsRequested += ShowSettings;
        SwapTo(menu);
    }

    private void StartPair(CampaignPair pair, bool joint, ulong? seed)
    {
        var opening = GameDataContext.Repository.Resolve("classical-mediterranean");
        var session = new GameSession(opening.World, opening.Ruleset, pair.Playable(opening.Scenario),
            seed ?? (ulong)Random.Shared.NextInt64(1, int.MaxValue), humanBattles: HumanBattleMode.Tactical,
            pair: pair, jointAlliance: joint);
        var screen = new MainGameScreen { Session = session, RepositoryRoot = GameDataContext.RepositoryRoot,
            StartAtCapital = true };
        WireObserverRestart(screen);
        SwapTo(screen);
        if (seed is not null)
        {
            session.ComputerBattles = ComputerBattleMode.Formula;
            session.RepeatInterruptedTurn = true;
        }
    }

    public void ShowNewGameFlow()
    {
        var flow = new NewGameFlow();
        flow.BackToMenuRequested += ShowMainMenu;
        flow.GameStarted += session =>
        {
            var screen = new MainGameScreen { Session = session, RepositoryRoot = GameDataContext.RepositoryRoot,
                StartAtCapital = true };
            WireObserverRestart(screen, flow.PlayerReports);
            SwapTo(screen);
        };
        SwapTo(flow);
    }

    /// <summary>
    /// <c>docs/tasks/T95.md</c> (#467), Owns addendum 2026-09-28: routes <see cref="LoadGameScreen.GameResumed"/>
    /// to the main game screen — the "only" grant this task adds for this file — mirroring
    /// <see cref="ShowNewGameFlow"/>'s own <c>GameStarted</c> handler exactly, so a resumed session
    /// reaches <see cref="MainGameScreen"/> the same way a newly started one already does, and
    /// <see cref="CurrentScreen"/> stays accurate through <see cref="SwapTo"/> either way.
    /// </summary>
    public void ShowLoadGame()
    {
        if (CurrentScreen is LoadGameScreen) return;
        var previous = CurrentScreen;
        var previousMode = previous?.ProcessMode ?? ProcessModeEnum.Inherit;
        if (previous is not null) previous.ProcessMode = ProcessModeEnum.Disabled;
        var screen = new LoadGameScreen();
        screen.BackRequested += () =>
        {
            if (previous is not null) previous.ProcessMode = previousMode;
            CurrentScreen = previous;
            RemoveChild(screen);
            screen.QueueFree();
        };
        screen.GameResumed += session => ShowResumedGame(session, screen.LastLoadedPath);
        // Keep the caller alive while choosing a file; Cancel restores that exact screen/session.
        screen.SetAnchorsPreset(LayoutPreset.FullRect);
        CurrentScreen = screen;
        AddChild(screen);
    }

    private void ShowResumedGame(GameSession session, string? path, ObserverLaunchOptions? segment = null)
    {
        var demo = session.ObserverShowcaseId is { } showcase
            ? ObserverDemo.Catalog().FirstOrDefault(candidate => candidate.Entry.Id == showcase)
            : null;
        var screen = new MainGameScreen
        {
            Session = session, OpenedPath = path, Demo = demo, RepositoryRoot = GameDataContext.RepositoryRoot,
            ObserverCheckpointLoaded = session.ObserverStrategistNationId is not null,
            ObserverFollowNationId = session.ObserverStrategistNationId,
            ObserverSegmentEnd = segment?.StopAfterRound, AutoStartObserver = segment?.AutoPlaySegment == true,
            ObserverPanelsAtStart = segment?.SidePanels, ObserverMinimapAtStart = segment?.MinimapLayers,
        };
        ConfigureSegment(screen, segment);
        WireObserverRestart(screen);
        SwapTo(screen);
    }

    private void ConfigureSegment(MainGameScreen screen, ObserverLaunchOptions? segment)
    {
        if (segment?.StopAfterRound is not { } target) return;
        var session = screen.Session;
        if (session.IsGameOver || target <= session.State.Calendar.TurnIndex)
            throw new ArgumentException("The segment must end after the current round of a running campaign.");
        if (segment.SaveCheckpoint is { } path && File.Exists(path))
            throw new ArgumentException($"Checkpoint '{path}' already exists. Choose a new file.");

        screen.ObserverSegmentFinished += () =>
        {
            var exitCode = 0;
            try
            {
                if (segment.SaveCheckpoint is { } path)
                {
                    if (!session.TryBuildSaveGame(out var save, out var refusal))
                        throw new InvalidOperationException(refusal);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    SaveManager.WriteFile(path, save, overwrite: false);
                }
                GD.Print($"Observer segment complete: round={session.State.Calendar.TurnIndex} hash={GameStateHash.Compute(session.State)} checkpoint={segment.SaveCheckpoint}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SaveWriteException or InvalidOperationException)
            {
                GD.PushError($"Observer checkpoint failed: {ex.Message}");
                exitCode = 1;
            }
            if (!segment.QuitAfterCheckpoint) return;
            if (exitCode == 0 && session.IsGameOver)
                GetTree().CreateTimer(3).Timeout += () => GetTree().Quit();
            else
                GetTree().Quit(exitCode);
        };
    }

    public void ShowSettings()
    {
        var screen = new SettingsScreen();
        screen.BackRequested += ShowMainMenu;
        SwapTo(screen);
    }

    private void SwapTo(Control screen)
    {
        AppDiagnostics.Detail(DiagnosticEvent.Screen, screen.GetType().Name);
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        screen.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(screen);
        CurrentScreen = screen;
    }
}
