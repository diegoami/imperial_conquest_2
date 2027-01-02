using Godot;
using IC2.Engine.Presentation;
using IC2.Slice.UI;

namespace IC2.Slice.Checks;

public partial class IndependentPanelsCheck : Control
{
    private bool _ok = true;
    private static readonly string[] Ids = { "Overview", "Object", "News", "Log" };

    public override async void _Ready()
    {
        try
        {
            Theme = AppTheme.Current;
            new SidePanelToggle().Set(true);
            foreach (var scheme in ColorSchemes.All)
            {
                Appearance.ApplyColors(scheme, this);
                var data = GameDataContext.Repository.Resolve("classical-mediterranean");
                var session = new GameSession(data.World, data.Ruleset, data.Scenario, seedOverride: 1, humanSeatNationId: "rome");
                var game = new MainGameScreen { Session = session, RepositoryRoot = GameDataContext.RepositoryRoot };
                game.SetAnchorsPreset(LayoutPreset.FullRect);
                AddChild(game);
                game.SubmitForCheck("invalid-panel-layout-check");
                var state = session.State;
                var commands = game.CommandTable.IssuedCount;
                foreach (var size in new[] { new Vector2I(1500, 850), new Vector2I(1000, 650) })
                {
                    Size = size;
                    if (DisplayServer.GetName() != "headless")
                    {
                        GetWindow().ContentScaleSize = size;
                        GetWindow().Size = size == new Vector2I(1000, 650) ? new Vector2I(1500, 975) : size;
                    }
                    await Settle();
                    game.Panels.SetOpen("Overview", true);
                    var view = game.Panels.ViewMenu.GetPopup();
                    var panelsButton = game.Panels.ToolbarMenu;
                    Check(panelsButton.Icon is not null && string.IsNullOrEmpty(panelsButton.Text)
                        && panelsButton.AccessibilityName == "Panels" && panelsButton.TooltipText.Contains("Panels"),
                        "the Panels menu uses a labelled icon");
                    // Geometry is fixed across palettes and window sizes. Leave frame budget for all 16 panel layouts.
                    if (scheme.Id == ColorSchemes.DefaultId && size.X == 1500)
                    {
                        var previous = game.CommandStrip.Selection;
                        foreach (var selection in new[] { UnitStripSelection.OwnArmy, UnitStripSelection.OwnFleet, UnitStripSelection.OwnFleetCarryingArmy })
                        {
                            game.CommandStrip.SetSelection(selection);
                            await Settle();
                            var icons = game.CommandStrip.Buttons.Where(b => b.Icon is not null).ToArray();
                            Check(icons.Length > 0 && icons.All(b => b.ExpandIcon && b.GetThemeConstant("icon_max_width") == 18
                                && b.Size.X == 26 && b.Size.Y == 26 && b.AccessibilityName.Length > 0),
                                $"{selection} icons fit compact buttons");
                        }
                        game.CommandStrip.SetSelection(previous);
                        await Settle();
                    }
                    var toolbar = panelsButton.GetPopup();
                    Check(game.MenuBar.IsAncestorOf(game.Panels.ViewMenu)
                        && game.Toolbar.IsAncestorOf(game.Panels.ToolbarMenu), "panel controls share existing rows");
                    foreach (var id in Ids)
                    {
                        game.Panels.SetOpen(id, true);
                        game.Panels.Frame(id).FindChild("Close" + id, true, false)!.EmitSignal(BaseButton.SignalName.Pressed);
                        Check(!game.Panels.IsOpen(id), id + " closes from its own frame");
                        view.EmitSignal(PopupMenu.SignalName.IndexPressed, Array.IndexOf(Ids, id));
                        Check(game.Panels.IsOpen(id), id + " reopens from View");
                    }
                    var cities = game.AreaMapView.StripButtonForCheck("area_map.show_cities")!;
                    Check(cities.Size.X <= 24 && cities.Size.Y <= 24, "overview controls fit a single compact row");
                    toolbar.EmitSignal(PopupMenu.SignalName.IndexPressed, toolbar.ItemCount - 1);
                    Check(!cities.IsVisibleInTree() && game.AreaMapView.IsVisibleInTree(), "hide tools independently of map");
                    view.EmitSignal(PopupMenu.SignalName.IndexPressed, view.ItemCount - 1);
                    var mapWithoutPanels = 0f;
                    foreach (var button in game.Toolbar.Buttons.Where(button => button.Icon is not null))
                        Check(button.Size.X <= 32.5f && button.Size.Y <= 32.5f
                            && button.AccessibilityName.Length > 0, $"compact main icon {button.Name} retains accessible 32px target: {button.Size}");
                    for (var mask = 0; mask < 16; mask++)
                    {
                        for (var i = 0; i < Ids.Length; i++) game.Panels.SetOpen(Ids[i], (mask & (1 << i)) != 0);
                        await Settle();
                        toolbar.EmitSignal(PopupMenu.SignalName.AboutToPopup);
                        var bounds = new Rect2(GlobalPosition, Size);
                        Check(game.SideColumn.Visible == (mask != 0), $"{scheme.Id}/{size}/{mask}: empty column releases space");
                        Check(bounds.Encloses(game.Panels.ToolbarMenu.GetGlobalRect()), "reopen controls remain inside screen");
                        if (mask == 0) mapWithoutPanels = game.MapView.Size.X;
                        else Check(game.MapView.Size.X < mapWithoutPanels, "visible panels consume only their column");
                        if (mask == 5)
                        {
                            var overview = game.Panels.Frame("Overview");
                            var news = game.Panels.Frame("News");
                            var content = (Control)game.AreaMapView.GetParent();
                            var scroller = (ScrollContainer)content.GetParent();
                            Check(Math.Abs(scroller.Size.Y - content.GetCombinedMinimumSize().Y) <= 1
                                && news.Size.Y > overview.Size.Y
                                && Math.Abs(news.GetRect().End.Y - game.Panels.Size.Y) <= 1,
                                "with the minimap and News alone, the minimap fits its content and News fills the rest");
                        }
                        foreach (var id in Ids)
                        {
                            var frame = game.Panels.Frame(id);
                            Check(!frame.Visible || (bounds.Encloses(frame.GetGlobalRect()) && frame.Size.Y > 28), id + " fits when open");
                            Check(toolbar.IsItemChecked(Array.IndexOf(Ids, id)) == frame.Visible, id + " toggle reflects panel choice");
                        }
                    }
                    game.Panels.SetOpen("Overview", false);
                    game.SidePanelButton.EmitSignal(BaseButton.SignalName.Pressed);
                    await Settle();
                    game.NewsLog.ShowLatest();
                    Check(!game.SideColumn.Visible, "arriving news respects global hide");
                    game.SidePanelButton.EmitSignal(BaseButton.SignalName.Pressed);
                    await Settle();
                    Check(game.SideColumn.Visible && !game.Panels.IsOpen("Overview"), "global reopen preserves independent choices");
                    game.Panels.SetOpen("Object", false);
                    var city = session.State.Cities.First().Id;
                    game.ContextPanel.ShowCity(city);
                    game.Panels.SetOpen("Object", true);
                    Check(game.ContextPanel.SubjectForCheck == "City:" + city, "selection updates while hidden");
                    game.Panels.SetOpen("Object", false);
                    var army = session.State.Armies.First();
                    game.ContextPanel.ShowArmy(army.Id);
                    game.Panels.SetOpen("Object", true);
                    Check(game.ContextPanel.SubjectForCheck == "Army:" + army.Id, "army inspection updates while hidden");
                    if (session.State.Fleets.FirstOrDefault() is { } fleet)
                    {
                        game.Panels.SetOpen("Object", false);
                        game.ContextPanel.ShowFleet(fleet.Id);
                        game.Panels.SetOpen("Object", true);
                        Check(game.ContextPanel.SubjectForCheck == "Fleet:" + fleet.Id, "fleet inspection updates while hidden");
                    }
                    game.Panels.SetOpen("News", false);
                    Check(game.NewsLog.DismissedByPlayer, "hiding News uses existing dismissal policy");
                    game.Panels.SetOpen("News", true);
                    Check(game.NewsLog.Visible && !game.NewsLog.DismissedByPlayer, "News reopens through existing formatter");
                    await Settle();
                    if (DisplayServer.GetName() != "headless")
                    {
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        var output = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "../artifacts/ui/v0.11-panels"));
                        System.IO.Directory.CreateDirectory(output);
                        Check(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(output, $"{scheme.Id}-{size.X}.png")) == Error.Ok, "saved panel capture");
                        game.Panels.SetOpen("Overview", true);
                        await Settle();
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        Check(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(output, $"{scheme.Id}-{size.X}-all.png")) == Error.Ok, "saved all-panel capture");
                    }
                }
                Check(ReferenceEquals(state, session.State) && commands == game.CommandTable.IssuedCount, "panel actions issue no command and preserve campaign/RNG state");
                RemoveChild(game); game.QueueFree();
                await Settle();
            }
        }
        catch (Exception ex) { Check(false, ex.ToString()); }
        new SidePanelToggle().Set(true);
        GD.Print($"IndependentPanelsCheck: exiting with code {(_ok ? 0 : 1)}.");
        CheckExit.Quit(this, _ok ? 0 : 1);
    }

    private async Task Settle() { for (var i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private void Check(bool condition, string message) { if (!condition) GD.PrintErr("FAIL: " + message); _ok &= condition; }
}
