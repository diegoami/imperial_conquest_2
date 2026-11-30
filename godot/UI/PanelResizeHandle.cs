using Godot;

namespace IC2.Slice.UI;

internal partial class PanelResizeHandle : Control
{
    private const float Thickness = 8f;
    private bool _hovered;
    private bool _dragging;
    private float _origin;

    public bool Horizontal { get; init; }
    public event Action? DragStarted;
    public event Action<float>? Dragged;

    public override void _Ready()
    {
        CustomMinimumSize = Horizontal ? new Vector2(Thickness, 0) : new Vector2(0, Thickness);
        MouseDefaultCursorShape = Horizontal ? CursorShape.Hsize : CursorShape.Vsize;
        Resized += QueueRedraw;
        MouseEntered += () => { _hovered = true; QueueRedraw(); };
        MouseExited += () => { _hovered = false; QueueRedraw(); };
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
            {
                _dragging = false;
                _hovered = false;
            }
            QueueRedraw();
        };
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            _dragging = button.Pressed;
            if (_dragging)
            {
                _origin = Axis(button.GlobalPosition);
                DragStarted?.Invoke();
            }
            QueueRedraw();
            AcceptEvent();
        }
        else if (_dragging && input is InputEventMouseMotion motion)
        {
            Dragged?.Invoke(Axis(motion.GlobalPosition) - _origin);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        var center = Size / 2f;
        var line = Horizontal ? new Vector2(0, 14) : new Vector2(14, 0);
        var color = _hovered || _dragging ? UiKit.AccentColor : UiKit.MutedTextColor;
        DrawLine(center - line, center + line, color, 2f, antialiased: true);
    }

    private float Axis(Vector2 point) => Horizontal ? point.X : point.Y;
}
