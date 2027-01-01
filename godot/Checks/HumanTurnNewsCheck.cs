using Godot;
using IC2.Engine.Model;
using IC2.Engine.News;
using IC2.Engine.Presentation;
using IC2.Slice.Screens;
using IC2.Slice.UI;

namespace IC2.Slice.Checks;

/// <summary>T260: persistent dismissal, newest-first reports, date and real scroll geometry.</summary>
public partial class HumanTurnNewsCheck : Node
{
    private static readonly string WeekHeading = NewsLogWriter.RenderWeekHeader(11, "Summer", 270);
    private bool _ok = true;

    public override async void _Ready()
    {
        try
        {
            await SingleHuman();
            await Hotseat();
            await DateAndLayout();
        }
        catch (Exception ex) { GD.PrintErr($"HumanTurnNewsCheck: {ex}"); _ok = false; }
        GD.Print($"HumanTurnNewsCheck: exiting with code {(_ok ? 0 : 1)}.");
        CheckExit.Quit(this, _ok ? 0 : 1);
    }

    private static GameSession Build(bool hotseat, int season = 0, int week = 1, int? turnIndex = null)
    {
        var data = GameDataContext.Repository.Resolve("toy-3city");
        var initial = new GameSession(data.World, data.Ruleset, data.Scenario, seedOverride: 1, humanSeatNationId: "north");
        var log = NewsLog.Empty;
        for (var i = 0; i < 40; i++) log = log.Append(new NewsEntry(i switch
        {
            0 => "272 BC",
            1 => WeekHeading,
            _ => $"Report {i}\n  Detail {i} [b]"
        }), data.Ruleset.NewsLog);
        var state = initial.State with {
            Calendar = initial.State.Calendar with { SeasonIndex = season, Week = week,
                TurnIndex = turnIndex ?? initial.State.Calendar.TurnIndex },
            NewsLog = log,
            Armies = ValueList.From(initial.State.Armies.Where(a => a.Nation == "north")),
            Fleets = ValueList.From(initial.State.Fleets.Where(f => f.Nation == "north")),
            Relations = initial.State.Relations.WithRelation("north", "south", data.Ruleset.Diplomacy.StateCodes.Alliance),
            Nations = ValueList.From(initial.State.Nations.Select(n => n with {
                Control = hotseat || n.Id == "north" ? SeatControl.Human : SeatControl.Ai, Unity = 900, Treasury = 1000 })) };
        var save = new SaveGame(state.SchemaVersion, "news-check", "news-check", state.ScenarioId,
            state.WorldId, state.RulesetId, state);
        return new GameSession(data.World, data.Ruleset, data.Scenario, save);
    }

    private MainGameScreen AddMain(GameSession session)
    {
        var main = new MainGameScreen { Session = session, RepositoryRoot = GameDataContext.RepositoryRoot,
            Size = GetViewport().GetVisibleRect().Size };
        AddChild(main);
        return main;
    }

    private async Task Settle()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static RichTextLabel Text(MainGameScreen main) => main.NewsLog.FindChildren("*", "RichTextLabel", true, false)
        .OfType<RichTextLabel>().Single();

    private void Latest(MainGameScreen main)
    {
        var text = Text(main);
        var last = main.Session.State.NewsLog.Slots.Last(e => !string.IsNullOrWhiteSpace(e.Text)).Text;
        var bar = text.GetVScrollBar();
        var visible = text.GetParsedText();
        Check(main.NewsLog.Visible && visible.Contains(last, StringComparison.Ordinal), "human view shows the latest reports");
        Check(visible.StartsWith(last.Trim(), StringComparison.Ordinal),
            "newest entry is first and retains its multiline detail and literal brackets");
        Check(bar.Value <= bar.MinValue + 1, "report view opens at the newest top");
    }

    private async Task SingleHuman()
    {
        var session = Build(false);
        var before = session.State;
        var events = 0;
        session.EventsPublished += _ => events++;
        var main = AddMain(session);
        await Settle();
        Latest(main);
        Check(session.State == before && events == 0, "initial presentation changes no state/RNG and publishes no command events");
        foreach (var log in new[] { Text(main), main.CommandLog })
        {
            var size = log.GetThemeFontSize("normal_font_size");
            log._GuiInput(new InputEventMouseButton { CtrlPressed = true, Pressed = true, ButtonIndex = MouseButton.WheelUp });
            Check(log.GetThemeFontSize("normal_font_size") == size + 1, "Ctrl+wheel enlarges each log");
        }
        main.Panels.Frame("News").FindChild("CloseNews", true, false)!.EmitSignal(BaseButton.SignalName.Pressed);
        main.SubmitForCheck("status");
        Check(!main.NewsLog.Visible, "ordinary commands respect dismissal within the current turn");
        main.NewsLog.Toggle();
        await Settle();
        Latest(main);
        main.NewsLog.Toggle();
        var turn = session.State.Calendar.TurnIndex;
        main.SubmitForCheck("end");
        await Settle();
        Check(session.State.ActiveNationId == "north" && session.State.Calendar.TurnIndex > turn,
            "the same human seat begins a new round after AI play");
        Check(!main.NewsLog.Visible, "dismissal survives the next human turn");
        main.NewsLog.Toggle();
        await Settle();
        Latest(main);
        RemoveChild(main); main.QueueFree();
        await Settle();
    }

    private async Task Hotseat()
    {
        var session = Build(true);
        var main = AddMain(session);
        await Settle();
        main.SubmitForCheck("end");
        await Settle();
        Check(main.ActiveOverlay is HotseatHandoffScreen, "human seat change first shows the existing handoff curtain");
        Check(!main.NewsLog.Visible, "incoming reports are not exposed before handoff acknowledgement");
        if (main.ActiveOverlay is HotseatHandoffScreen screen) screen.Continue();
        await Settle();
        Latest(main);
        main.NewsLog.Dismiss();
        main.SubmitForCheck("end");
        await Settle();
        if (main.ActiveOverlay is HotseatHandoffScreen next) next.Continue();
        await Settle();
        Check(!main.NewsLog.Visible, "dismissal survives acknowledged hotseat handoff");
        RemoveChild(main); main.QueueFree();
    }

    private async Task DateAndLayout()
    {
        // A loaded campaign's global turn must not be mistaken for its repeating seasonal week.
        var session = Build(false, season: 1, week: 11, turnIndex: 73);
        var main = AddMain(session);
        await Settle();
        var date = main.FindChildren("CampaignDate", "Label", true, false).OfType<Label>().Single();
        Check(date.Text.Contains("Summer", StringComparison.Ordinal), "loaded summer appears in top-right date");
        Check(date.Text.StartsWith("Turn 73 · ", StringComparison.Ordinal)
            && date.Text.Contains("Week 11", StringComparison.Ordinal),
            "loaded date leads with global turn 73 while seasonal week is 11");
        var text = Text(main);
        var rect = text.GetGlobalRect();
        var panelRect = main.NewsLog.GetGlobalRect();
        Check(rect.Size.Y > 0 && rect.Position.Y >= panelRect.Position.Y && rect.End.Y <= panelRect.End.Y + 1,
            "news text viewport fits inside the actual panel including the bottom line");
        var bar = text.GetVScrollBar();
        bar.Value = bar.MaxValue;
        await Settle();
        Check(bar.Page > 0 && bar.Value >= bar.MaxValue - bar.Page - 1,
            "long wrapped news scrolls fully to its last entry");
        Check(HasDateColors(text), "both week and year headings use the current theme accent");
        var previousColors = Appearance.AppliedColors;
        var nextColors = ColorSchemes.ById(previousColors.Id == "slate" ? "parchment" : "slate");
        try
        {
            var position = bar.Value;
            Appearance.ApplyColors(nextColors, GetTree().Root);
            await Settle();
            Check(HasDateColors(text) && Math.Abs(bar.Value - position) <= 1,
                "changing theme updates visible date headings at the current reading position");
        }
        finally { Appearance.ApplyColors(previousColors, GetTree().Root); }
        main.SubmitForCheck("end");
        await Settle();
        Check(date.Text.Contains("Autumn", StringComparison.Ordinal), "season updates when a turn crosses the boundary");
        Check(session.State.Calendar.TurnIndex == 74 && session.State.Calendar.Week == 1,
            "season boundary advances the global turn and resets only seasonal week");
        Check(date.Text.StartsWith("Turn 74 · ", StringComparison.Ordinal)
            && date.Text.Contains("Week 1 ·", StringComparison.Ordinal),
            "date still leads with global turn 74 after seasonal week resets to 1");
        RemoveChild(main); main.QueueFree();
        await Settle();
    }

    private static bool HasDateColors(RichTextLabel text)
    {
        var color = UiKit.AccentColor.ToHtml(false);
        return text.Text.Contains($"[color=#{color}]{WeekHeading}[/color]", StringComparison.Ordinal)
            && text.Text.Contains($"[color=#{color}]272 BC[/color]", StringComparison.Ordinal);
    }

    private void Check(bool condition, string message)
    {
        GD.Print((condition ? "PASS: " : "FAIL: ") + message);
        _ok &= condition;
    }
}
