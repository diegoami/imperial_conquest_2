using Godot;

namespace IC2.Slice.UI;

/// <summary>Each log has its own reading size. Leave unmodified wheel events to RichTextLabel.</summary>
public partial class ZoomableLog : RichTextLabel
{
    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { CtrlPressed: true, Pressed: true } wheel
            && wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var size = GetThemeFontSize("normal_font_size");
            AddThemeFontSizeOverride("normal_font_size",
                Math.Clamp(size + (wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1), 10, 32));
            AcceptEvent();
            return;
        }
        base._GuiInput(input);
    }
}
