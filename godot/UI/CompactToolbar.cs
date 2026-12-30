using Godot;

namespace IC2.Slice.UI;

/// <summary>Compact illustrations with four pixels of padding, with theme feedback preserved.</summary>
public static class CompactToolbar
{
    public static void Apply(Button button, int iconSize = 24)
    {
        button.ExpandIcon = true;
        button.AddThemeConstantOverride("icon_max_width", iconSize);
        button.CustomMinimumSize = new Vector2(iconSize + 8, iconSize + 8);
        button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled", "hover_pressed" })
        {
            var style = (StyleBox)button.GetThemeStylebox(state).Duplicate();
            style.ContentMarginLeft = style.ContentMarginRight = 4;
            style.ContentMarginTop = style.ContentMarginBottom = 4;
            button.AddThemeStyleboxOverride(state, style);
        }
    }
}
