using Godot;
using IC2.Engine.Presentation;

namespace IC2.Slice.UI;

/// <summary>The last 100 activity results, shown as plain text with the newest block first.</summary>
public partial class CommandHistoryPanel : ZoomableLog
{
    public CommandResultHistory History { get; } = new();
    public required Func<string> ViewerKey { get; init; }
    public string LatestResult => History.LatestResult;

    public override void _Ready()
    {
        Name = "CommandHistory";
        BbcodeEnabled = false;
        ScrollActive = true;
        ScrollFollowing = false;
        SelectionEnabled = true;
        FocusMode = FocusModeEnum.All;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddThemeColorOverride("default_color", UiKit.TextColor);
        AddThemeFontSizeOverride("normal_font_size", AppTheme.Note);
        UiKit.SetHint(this, "Last 100 command results, newest at the top. Cleared when the viewing player changes.", true);
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree()) ScrollToLatest();
        };
        SynchronizeViewer();
    }

    public override void _Process(double delta) => SynchronizeViewer();

    public void AppendResult(string result, string? details = null)
    {
        SynchronizeViewer();
        History.Append(result);
        if (!string.IsNullOrWhiteSpace(result)) RefreshText();
        RefreshTooltip();
        if (details is not null) TooltipText += "\n" + details;
    }

    public void SynchronizeViewer()
    {
        var before = History.LatestResult;
        var count = History.Count;
        History.SetViewer(ViewerKey());
        if (count != History.Count || before != History.LatestResult)
        {
            RefreshText();
            RefreshTooltip();
        }
    }

    private void RefreshText()
    {
        Text = string.Join('\n', History.Entries.Reverse());
        ScrollToLatest();
    }

    private void ScrollToLatest() => GetVScrollBar().Value = 0;

    private void RefreshTooltip() => TooltipText = "Log · Ctrl+wheel to resize text\n" + History.LatestResult;
}
