using Godot;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Slice.UI;

namespace IC2.Slice.Checks;

public partial class ObserverLoopCheck : Control
{
    private bool _ok = true;
    public override async void _Ready()
    {
        var preferences = SettingsScreen.Current;
        SetAnchorsPreset(LayoutPreset.FullRect);
        try
        {
            var unusual = new UserSettings { ObserverFollowMoves = false, ObserverSpeedPercent = 800,
                ObserverTacticalBattles = false, ObserverComputerBattlesOnMap = false }.WithWatchedNations("classical-mediterranean", new List<string>());
            SettingsScreen.Commit(unusual);
            var root = new AppRoot(); root.SetAnchorsPreset(LayoutPreset.FullRect); AddChild(root);
            Check(root.CurrentScreen is MainMenu, "no launch option preserves the menu");
            CheckThrows(() => ObserverDemo.Load("unknown"), "unknown showcase is rejected");
            var menu = (MainMenu)root.CurrentScreen!;
            menu.FindChild("WatchStrategist", owned: false).EmitSignal(Button.SignalName.Pressed);
            var choice = (OptionButton)menu.FindChild("ShowcaseNation", owned: false);
            Check(choice.ItemCount == ObserverDemo.Catalog().Length && choice.GetItemText(choice.Selected).StartsWith("Macedonia · Win"),
                "menu offers the current catalogue and selects Macedonia");
            ((CheckBox)menu.FindChild("ShowcasePaused", owned: false)).ButtonPressed = true;
            menu.FindChild("StartShowcase", owned: false).EmitSignal(Button.SignalName.Pressed);
            var demo = (MainGameScreen)root.CurrentScreen!;
            demo.SetProcess(false);
            Check(!demo.ObserverPlayback.IsRunning && demo.ObserverWatches("macedonia") && !demo.ObserverWatches("rome")
                && demo.Session.ObserverStrategistNationId == "macedonia" && demo.Demo?.Seed == 60182,
                "catalog pins the Strategist and watched nation despite empty preferences");
            demo.ObserverPlay();
            Check(demo.ObserverPlayback.IsRunning, "paused showcase starts on Play");
            demo.ObserverPause();
            Check(demo.Session.ObserverTacticalBattles && demo.Session.StrategistImprovedGeneral
                && demo.Session.ComputerBattles == ComputerBattleMode.Map && demo.Session.LegacyMapPeace
                && demo.Session.RepeatInterruptedTurn == false && demo.ObserverBattleChoice.Disabled
                && demo.ObserverLoopChoice.Disabled && !demo.ObserverSpeedChoice.Disabled && SettingsScreen.Current == unusual,
                "showcase locks historical rules but leaves speed adjustable and preferences intact");
            var checkpointPath = Path.Combine(ProjectSettings.GlobalizePath("user://"), $"observer-check-{Guid.NewGuid():N}.json");
            try
            {
                var initial = IC2.Engine.Core.GameStateHash.Compute(demo.Session.State);
                demo.SaveAsForCheck(checkpointPath);
                Check(File.Exists(checkpointPath), "Save As writes a native showcase checkpoint");
                root.ShowLoadGame();
                ((LoadGameScreen)root.CurrentScreen!).ContinueForCheck(checkpointPath);
                if (root.CurrentScreen is MainGameScreen resumed)
                {
                    Check(resumed is { ObserverPresentationPaused: true, Demo.Nation: "macedonia" }
                        && resumed.ObserverBattleChoice.Disabled && resumed.Session.ObserverTacticalBattles
                        && IC2.Engine.Core.GameStateHash.Compute(resumed.Session.State) == initial,
                        "Load Game resumes the same Macedonia showcase paused with its tactical settings");
                }
                else Check(false, "Load Game opens the native showcase checkpoint");
            }
            finally { if (File.Exists(checkpointPath)) File.Delete(checkpointPath); }
            var presentation = ObserverLaunchOptions.Parse(["--observe-demo=macedonia", "--observe-panels=minimap,news",
                "--observe-minimap=towns,armies,fleets"]);
            root.StartObserverCampaign(false, demo: ObserverDemo.Load("macedonia"), segment: presentation);
            var recording = (MainGameScreen)root.CurrentScreen!;
            Check(recording.Panels.IsOpen("Overview") && recording.Panels.IsOpen("News")
                && !recording.Panels.IsOpen("Object") && !recording.Panels.IsOpen("Log"),
                "recording starts with only the requested side panels");
            AreaMapHighlightKind[] layers = [AreaMapHighlightKind.Cities, AreaMapHighlightKind.Armies, AreaMapHighlightKind.Fleets];
            var playerTiles = layers.SelectMany(layer => AreaMapHighlights.TilesFor(recording.Session.State, layer, "macedonia")).ToHashSet();
            recording.SetViewedNation("rome");
            Check(recording.AreaMapView.ActiveHighlightsForCheck.ToHashSet().SetEquals(layers)
                && recording.AreaMapView.HighlightTilesForCheck.SetEquals(playerTiles),
                "the recording minimap marks only the Strategist's towns, armies and fleets even when inspecting another nation");
            Check(SettingsScreen.Current == unusual, "recording presentation flags leave user preferences intact");
            root.ShowMainMenu();
            var pairs = (MainMenu)root.CurrentScreen!;
            pairs.FindChild("TwoSeatCampaigns", owned: false).EmitSignal(Button.SignalName.Pressed);
            var pairChoice = (OptionButton)pairs.FindChild("CampaignPair", owned: false);
            Check(pairChoice.ItemCount == 3, "menu lists the three pair starts");
            pairChoice.Select(2);
            ((CheckBox)pairs.FindChild("JointAlliance", owned: false)).ButtonPressed = true;
            pairs.FindChild("BeginTwoSeatCampaign", owned: false).EmitSignal(Button.SignalName.Pressed);
            var paired = (MainGameScreen)root.CurrentScreen!;
            Check(paired.Session.State.JointAlliance?.Id == "illyria-greece"
                && paired.Session.State.Nations.Count(nation => nation.Control == SeatControl.Human) == 2,
                "menu starts Illyria and Greece with the joint alliance");
            foreach (var opening in ObserverDemo.JointStarts())
            {
                root.ShowMainMenu();
                var starts = (MainMenu)root.CurrentScreen!;
                starts.FindChild("TwoSeatCampaigns", owned: false).EmitSignal(Button.SignalName.Pressed);
                starts.FindChild($"RecordedPair_{opening.Pair}", owned: false).EmitSignal(Button.SignalName.Pressed);
                var recorded = (MainGameScreen)root.CurrentScreen!;
                Check(recorded.Session.State.JointAlliance?.Id == opening.Pair
                    && recorded.Session.ComputerBattles == ComputerBattleMode.Formula
                    && recorded.Session.RepeatInterruptedTurn == true, $"recorded start {opening.Pair} uses the joint rule and standard settings");
            }
            root.StartObserverCampaign(true);
            var main = (MainGameScreen)root.CurrentScreen!;
            main.SetProcess(false);
            Check(main.Session.Scenario.Id == "classical-mediterranean" && main.Session.Ruleset.Id == "classical-faithful",
                "direct startup uses Classical Faithful");
            Check(main.Session.IsObserverMode && main.Session.State.Nations.All(n => n.Control == SeatControl.Ai), "no human seat");
            Check(main.ObserverPlayback.IsRunning && !main.ObserverPresentationPaused, "direct launch starts running");
            Check(main.ObserverLoopNation is not null && main.Session.State.Nations.Count(n => main.ObserverWatches(n.Id)) == 1,
                "loop watches exactly one live civilization even when remembered list is empty");
            Check(main.ObserverFollowChoice.ButtonPressed && main.ObserverFollowChoice.Disabled && main.ObserverSpeedChoice.GetSelectedId() == 800 && !main.ObserverSpeedChoice.Disabled,
                "loop follows moves and respects campaign speed");
            main.ObserverPause(); var state = main.Session.State;
            main._Process(20);
            Check(main.Session.State == state, "paused loop neither advances nor restarts");
            main.SetObserverLoop(false);
            Check(main.ObserverLoopNation is null && !main.ObserverFollowChoice.ButtonPressed && main.ObserverSpeedChoice.GetSelectedId() == 800,
                "leaving loop restores remembered presentation choices");
            Check(SettingsScreen.Current == unusual, "loop does not write user preferences");
            Check(ObserverLaunchOptions.Parse(new[] { "--observe-loop", "--observe-follow=rome" }).FollowNationId == "rome",
                "launch parse keeps the pinned nation");
            CheckThrows(() => ObserverLaunchOptions.Parse(new[] { "--observe-follow=rome" }), "--observe-follow without --observe is rejected");
            CheckThrows(() => ObserverLaunchOptions.Parse(new[] { "--observe-loop", "--observe-follow=" }), "an empty --observe-follow is rejected");
            root.StartObserverCampaign(true, followNationId: "rome");
            main = (MainGameScreen)root.CurrentScreen!; main.SetProcess(false);
            Check(main.ObserverLoopNation == "rome", "pinned loop watches the requested nation");
            main._Process(1);
            Check(main.ObserverLoopNation == "rome", "the pin survives loop ticks");
            var pin = new ContinuousObserverPolicy(_ => throw new InvalidOperationException("pinned viewpoint consumed the chooser"), "rome");
            var pinWatched = pin.SelectSurvivor(main.Session.State, main.Session.Scenario);
            Check(pinWatched == "rome" && pin.WatchedNationId == "rome", "the pin selects itself without consuming the chooser");
            var fallback = new ContinuousObserverPolicy(_ => 0, "atlantis");
            var picked = fallback.SelectSurvivor(main.Session.State, main.Session.Scenario);
            Check(picked is not null && fallback.WatchedNationId == picked, "an unknown pin falls back to selection");
            CheckThrows(() => root.StartObserverCampaign(true, followNationId: "atlantis"), "a nation outside the scenario seats is rejected");
            main.ObserverPause(); main.SetObserverLoop(false);
            if (OS.GetCmdlineUserArgs().Contains("--capture"))
            {
                // Optional real-renderer QA; never called by the headless CI lane.
                main.SetObserverLoop(true); main.ObserverPlay();
                GetWindow().Mode = Window.ModeEnum.Windowed;
                GetWindow().ContentScaleFactor = 1;
                GetWindow().Size = new Vector2I(1920, 1080);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Size = GetViewportRect().Size;
                root.Size = Size;
                main.Size = Size;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var folder = System.IO.Path.Combine(GameDataContext.RepositoryRoot, "artifacts", "observer", "v0.11");
                System.IO.Directory.CreateDirectory(folder);
                GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(folder, "loop-controls.png"));
                main.ObserverPause(); main.SetObserverLoop(false);
            }
            var seed = state.RandomSeed;
            root.StartObserverCampaign(false);
            main = (MainGameScreen)root.CurrentScreen!; main.SetProcess(false); main.ObserverPause();
            Check(main.Session.State.RandomSeed != seed && main.ObserverLoopNation is null, "fresh launch reseeds independently of loop choice");
            RemoveChild(root); root.QueueFree();

            var toy = GameDataContext.Repository.Resolve("toy-3city");
            var scenario = toy.Scenario with { TurnLimit = 0,
                Seats = ValueList.From(toy.Scenario.Seats.Select(s => s with { Control = SeatControl.Ai })) };
            main = new MainGameScreen { Session = new GameSession(toy.World, toy.Ruleset, scenario),
                RepositoryRoot = GameDataContext.RepositoryRoot, AutoStartObserver = true, StartObserverLoop = true };
            var restarts = 0; main.ObserverRestartRequested += () => restarts++;
            AddChild(main); main.SetProcess(false);
            main._Process(2);
            Check(restarts == 0, "completed campaign holds its ending before restart");
            main.ObserverPause(); main._Process(20);
            Check(restarts == 0, "pause freezes ending countdown");
            main.ObserverPlay(); main._Process(1.1);
            main._Process(20);
            Check(restarts == 1, "completed campaign requests exactly one restart after resuming");
            RemoveChild(main); main.QueueFree();
            main = new MainGameScreen { Session = new GameSession(toy.World, toy.Ruleset, scenario),
                RepositoryRoot = GameDataContext.RepositoryRoot, AutoStartObserver = true, StartObserverLoop = true };
            var endings = 0; var wrongRestarts = 0;
            main.ObserverCampaignFinished += ending => { if (ending.Length > 0) endings++; };
            main.ObserverRestartRequested += () => wrongRestarts++;
            AddChild(main); main.SetProcess(false); main._Process(4); main._Process(4);
            Check(endings == 1 && wrongRestarts == 0, "full-campaign capture finishes once at the real ending rather than restarting");
            RemoveChild(main); main.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        catch (Exception ex) { Check(false, ex.ToString()); }
        finally { SettingsScreen.Commit(preferences); }
        GD.Print($"ObserverLoopCheck: exiting with code {(_ok ? 0 : 1)}.");
        CheckExit.Quit(this, _ok ? 0 : 1);
    }

    private void Check(bool condition, string message)
    {
        if (condition) GD.Print("PASS: " + message);
        else { _ok = false; GD.PrintErr("FAIL: " + message); }
    }

    private void CheckThrows(Action action, string message)
    {
        try { action(); Check(false, message + " (no exception thrown)"); }
        catch (ArgumentException) { Check(true, message); }
    }
}
