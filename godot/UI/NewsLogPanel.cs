using Godot;
using IC2.Slice.Diagnostics;
using IC2.Engine.Presentation;
using System.Text.RegularExpressions;

namespace IC2.Slice.UI;

/// <summary>
/// The main game screen's news log — <c>docs/game-design.md</c> §"User interface" item 2: "persistent
/// and dismissible, not modal, browsed often but never blocking." Toggled by the bottom toolbar's own
/// "News" button (<see cref="MainGameScreen"/>); when hidden it neither draws nor accepts input, so it
/// never sits on top of the map the way the original's own news popups did. T235 reveals its latest
/// reports when a human strategic view is ready. T260 preserves the player's dismissal across turns.
/// </summary>
public partial class NewsLogPanel : Control
{
    private static readonly Regex DateHeading = new(@"^(?:Week[ \t]+\d+[ \t]+[^\r\n]+[ \t]+)?\d+[ \t]*BC$",
        RegexOptions.CultureInvariant);

    public required GameSession Session { get; init; }
    public bool ShowHeader { get; init; } = true;

    public bool DismissedByPlayer { get; private set; }

    private RichTextLabel _text = null!;
    private string[] _reports = [];
    private Color _headingColor;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;

        var panel = UiKit.MakePanel(AppTheme.NewsPanel);
        if (!ShowHeader) panel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        panel.SetAnchorsPreset(LayoutPreset.FullRect);
        panel.MouseFilter = MouseFilterEnum.Stop;
        AddChild(panel);

        var column = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", AppTheme.PanelGap);
        panel.AddChild(column);

        if (ShowHeader)
        {
            var header = new HBoxContainer();
            header.AddThemeConstantOverride("separation", AppTheme.PanelGap);
            column.AddChild(header);
            header.AddChild(UiKit.MakeLabel("News", AppTheme.Header, UiKit.AccentColor));
            header.AddChild(UiKit.MakeButton("Dismiss", Dismiss, AppTheme.Button));
        }

        _text = new ZoomableLog
        {
            CustomMinimumSize = new Vector2(0, 1),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            TooltipText = "News · Ctrl+wheel to resize text",
            ScrollActive = true,
            ScrollFollowing = false,
            BbcodeEnabled = true,
        };
        _text.AddThemeColorOverride("default_color", UiKit.TextColor);
        _text.AddThemeFontSizeOverride("normal_font_size", AppTheme.Body);
        _text.AddThemeStyleboxOverride("normal", new StyleBoxEmpty
        {
            ContentMarginBottom = AppTheme.PanelGap,
        });
        column.AddChild(_text);
        _text.ThemeChanged += RetintHeadings;
    }

    public void Toggle()
    {
        if (Visible) Dismiss();
        else ShowLatest();
    }

    public void Dismiss()
    {
        DismissedByPlayer = true;
        Visible = false;
    }

    /// <summary>Explicitly open the existing panel with the newest reports first.</summary>
    public void ShowLatest()
    {
        DismissedByPlayer = false;
        Visible = true;
        Refresh();
        Callable.From(() =>
        {
            if (IsInsideTree() && GodotObject.IsInstanceValid(_text))
                _text.ScrollToLine(0);
        }).CallDeferred();
    }

    /// <summary>Use the command's read-only formatter without consuming pending session outputs.</summary>
    public void Refresh()
    {
        var lines = AppDiagnostics.Operation(DiagnosticEvent.Command, "news", () => Session.ReadNewsLines(newestFirst: true),
            command: "news", turn: Session.State.Calendar.TurnIndex, nation: Session.State.ActiveNationId);
        _reports = lines.Where(line => !string.IsNullOrWhiteSpace(line) && line != "News log:")
            .Select(line => line.Trim()).ToArray();
        RenderReports();
    }

    private void RenderReports()
    {
        _headingColor = UiKit.AccentColor;
        var accent = _headingColor.ToHtml(false);
        _text.Text = string.Join('\n', _reports.Select(report =>
        {
            var escaped = report.Replace("[", "[lb]", StringComparison.Ordinal);
            return DateHeading.IsMatch(report) ? $"[color=#{accent}]{escaped}[/color]" : escaped;
        }));
    }

    private void RetintHeadings()
    {
        if (_headingColor == UiKit.AccentColor || _reports.Length == 0) return;
        var scroll = _text.GetVScrollBar();
        var position = scroll.Value;
        RenderReports();
        scroll.Value = position;
    }
}
