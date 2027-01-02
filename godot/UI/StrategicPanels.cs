using Godot;

namespace IC2.Slice.UI;

/// <summary>Visibility and adjustable heights for the panels to the right of the Unit map.</summary>
public partial class StrategicPanels : VBoxContainer
{
    private readonly Dictionary<string, (Control Frame, string Title, Action<bool>? Change, PanelResizeHandle? Divider)> _panels = new();
    private ScrollContainer? _overviewScroll;
    private Control? _overviewContent;
    private bool _fitOverview;
    public MenuButton ViewMenu { get; } = new() { Text = "View", SwitchOnHover = true };
    public MenuButton ToolbarMenu { get; } = new() { Flat = false };

    public override void _Ready() => Resized += FitOverview;

    public void SetToolbarHint(bool enabled) =>
        UiKit.SetHint(ToolbarMenu, "Panels\nShow or hide side panels and overview icons", enabled);

    public void BuildMenus(Control mapTools)
    {
        QolCommandIcons.Apply(ToolbarMenu, "panels", "Panels");
        if (ToolbarMenu.Icon is not null) CompactToolbar.Apply(ToolbarMenu);
        SetToolbarHint(true);
        foreach (var button in new[] { ViewMenu, ToolbarMenu })
        {
            var popup = button.GetPopup();
            var ids = _panels.Keys.ToArray();
            foreach (var id in ids) popup.AddCheckItem(_panels[id].Title);
            popup.AddSeparator();
            var icons = popup.ItemCount;
            popup.AddCheckItem("Overview icons");
            void Refresh()
            {
                for (var i = 0; i < ids.Length; i++)
                    popup.SetItemChecked(i, IsOpen(ids[i]));
                popup.SetItemChecked(icons, mapTools.Visible);
            }
            popup.IndexPressed += index =>
            {
                if (index == icons)
                {
                    mapTools.Visible = !mapTools.Visible;
                    Refresh();
                }
                else if (index >= 0 && index < ids.Length)
                {
                    var id = ids[(int)index];
                    SetOpen(id, !IsOpen(id));
                }
            };
            popup.AboutToPopup += Refresh;
            Refresh();
        }
    }
    public event Action? Changed;
    public event Action? OpenRequested;
    public bool AnyOpen => _panels.Values.Any(p => p.Frame.Visible);

    public void AddPanel(string id, string title, Control content, float weight, bool scroll = false, Action<bool>? change = null)
    {
        var frame = UiKit.MakePanel(UiKit.PanelColor);
        frame.Name = id + "Panel";
        frame.SizeFlagsVertical = SizeFlags.ExpandFill;
        frame.SizeFlagsStretchRatio = weight;
        // Compact framing leaves the existing content's own padding and scrolling intact.
        var style = (StyleBoxFlat)frame.GetThemeStylebox("panel").Duplicate();
        style.ContentMarginLeft = style.ContentMarginRight = 4;
        style.ContentMarginTop = style.ContentMarginBottom = 4;
        frame.AddThemeStyleboxOverride("panel", style);
        var divider = _panels.Count == 0 ? null : MakeDivider(id, frame);
        if (divider is not null)
            AddChild(divider);
        AddChild(frame);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 2);
        frame.AddChild(row);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(column);
        var close = new Button
        {
            Name = "Close" + id, Text = "×", Flat = true, AccessibilityName = "Close " + title,
            SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(22, 22),
        };
        close.AddThemeFontSizeOverride("font_size", 16);
        foreach (var state in new[] { "normal", "pressed", "hover", "disabled" })
            close.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        UiKit.SetHint(close, close.AccessibilityName, true);
        close.Pressed += () => SetOpen(id, false);
        row.AddChild(close);
        frame.AccessibilityName = title;
        frame.TooltipText = title;
        content.TooltipText = title;
        content.SizeFlagsVertical = SizeFlags.ExpandFill;
        if (scroll)
        {
            var scroller = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            column.AddChild(scroller);
            content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroller.AddChild(content);
            if (id == "Overview")
            {
                _overviewScroll = scroller;
                _overviewContent = content;
                content.MinimumSizeChanged += FitOverview;
            }
        }
        else column.AddChild(content);
        _panels.Add(id, (frame, title, change, divider));
        SyncDividers();
    }

    public Control Frame(string id) => _panels[id].Frame;
    public bool IsOpen(string id) => _panels[id].Frame.Visible;

    public void SetOpen(string id, bool open)
    {
        if (open) OpenRequested?.Invoke();
        var panel = _panels[id];
        panel.Change?.Invoke(open);
        Synchronize(id, open);
    }

    /// <summary>Reflect existing news dismissal/handoff visibility without changing its policy.</summary>
    public void Synchronize(string id, bool open)
    {
        var panel = _panels[id];
        panel.Frame.Visible = open;
        SyncDividers();
        Changed?.Invoke();
    }

    private PanelResizeHandle MakeDivider(string id, Control frame)
    {
        var divider = new PanelResizeHandle { Name = id + "Resize" };
        UiKit.SetHint(divider, "Drag to resize these panels.", true);
        Action<float>? drag = null;
        divider.DragStarted += () => drag = BeginPanelResize(frame);
        divider.Dragged += offset => drag?.Invoke(offset);
        return divider;
    }

    private void SyncDividers()
    {
        if (_overviewScroll is not null)
        {
            var overview = Frame("Overview");
            _fitOverview = overview.Visible && _panels.TryGetValue("News", out var news) && news.Frame.Visible
                && _panels.Values.Count(panel => panel.Frame.Visible) == 2;
            overview.SizeFlagsVertical = _fitOverview ? SizeFlags.Fill : SizeFlags.ExpandFill;
            FitOverview();
        }

        var hasVisiblePanel = false;
        foreach (var panel in _panels.Values.OrderBy(panel => panel.Frame.GetIndex()))
        {
            if (panel.Divider is { } divider)
                divider.Visible = !_fitOverview && hasVisiblePanel && panel.Frame.Visible;
            hasVisiblePanel |= panel.Frame.Visible;
        }
    }

    private void FitOverview()
    {
        if (_overviewScroll is null || _overviewContent is null) return;
        // Keep the entire minimap when it fits. On a short window it can scroll and News still has room.
        var height = _fitOverview ? Math.Min(_overviewContent.GetCombinedMinimumSize().Y, Size.Y / 2) : 0;
        _overviewScroll.CustomMinimumSize = new Vector2(0, height);
    }

    private Action<float>? BeginPanelResize(Control below)
    {
        var visible = _panels.Values.Where(panel => panel.Frame.Visible).Select(panel => panel.Frame)
            .OrderBy(frame => frame.GetIndex()).ToArray();
        var index = Array.IndexOf(visible, below);
        if (index <= 0)
            return null;
        var above = visible[index - 1];
        var heights = visible.Select(frame => frame.Size.Y).ToArray();
        // Keep the visible panels' total stretch weight so reopening a hidden panel still
        // gives it its own previous share of the column.
        var weightsPerPixel = visible.Sum(frame => frame.SizeFlagsStretchRatio) / heights.Sum();
        return distance =>
        {
            if (visible.Any(frame => !frame.Visible))
                return;
            var minimum = Math.Min(0f, above.GetCombinedMinimumSize().Y - heights[index - 1]);
            var maximum = Math.Max(0f, heights[index] - below.GetCombinedMinimumSize().Y);
            var offset = Math.Clamp(distance, minimum, maximum);
            for (var i = 0; i < visible.Length; i++)
            {
                var height = i == index - 1 ? heights[i] + offset : i == index ? heights[i] - offset : heights[i];
                visible[i].SizeFlagsStretchRatio = height * weightsPerPixel;
            }
        };
    }
}
