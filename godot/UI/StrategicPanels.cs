using Godot;

namespace IC2.Slice.UI;

/// <summary>Visibility and adjustable heights for the panels to the right of the Unit map.</summary>
public partial class StrategicPanels : VBoxContainer
{
    private readonly Dictionary<string, (Control Frame, Button Toggle, Action<bool>? Change, PanelResizeHandle? Divider)> _panels = new();
    public HBoxContainer Toggles { get; } = new();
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
        var column = new VBoxContainer();
        frame.AddChild(column);
        var header = new HBoxContainer();
        column.AddChild(header);
        var caption = UiKit.MakeLabel(title, AppTheme.Body, UiKit.AccentColor);
        caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(caption);
        var close = UiKit.MakeButton("×", () =>
        {
            SetOpen(id, false);
            _panels[id].Toggle.GrabFocus();
        }, AppTheme.Body);
        close.CustomMinimumSize = new Vector2(28, 24);
        close.Name = id + "Close";
        UiKit.SetHint(close, "Hide " + title, true);
        header.AddChild(close);
        content.SizeFlagsVertical = SizeFlags.ExpandFill;
        if (scroll)
        {
            var scroller = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            column.AddChild(scroller);
            content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroller.AddChild(content);
        }
        else column.AddChild(content);
        var toggle = new Button { Name = id + "Toggle", Text = title, ToggleMode = true,
            ButtonPressed = true, CustomMinimumSize = new Vector2(0, 28) };
        UiKit.SetHint(toggle, "Show or hide " + title, true);
        toggle.Toggled += open => SetOpen(id, open);
        Toggles.AddChild(toggle);
        _panels.Add(id, (frame, toggle, change, divider));
        SyncDividers();
    }

    public Control Frame(string id) => _panels[id].Frame;
    public Button Toggle(string id) => _panels[id].Toggle;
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
        panel.Toggle.SetPressedNoSignal(open);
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
        var hasVisiblePanel = false;
        foreach (var panel in _panels.Values.OrderBy(panel => panel.Frame.GetIndex()))
        {
            if (panel.Divider is { } divider)
                divider.Visible = hasVisiblePanel && panel.Frame.Visible;
            hasVisiblePanel |= panel.Frame.Visible;
        }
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
