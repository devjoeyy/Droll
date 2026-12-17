using Lantern.Tui.Components;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Rendering;

internal class TreeRenderer(ScreenBuffer frame, int deltaTicks)
{
    public void Draw(TuiComponent root, IReadOnlyList<PopupBase> popups)
    {
        if (!root.IsShown) return;
        var terminal = new TextStyle(ScreenBuffer.Cell.Blank.Foreground, ScreenBuffer.Cell.Blank.Background, TextWeight.Normal);
        Draw(root, terminal);
        foreach (var popup in popups) Draw(popup, StyleOf(root, terminal));
    }

    private void Draw(TuiComponent component, TextStyle parent)
    {
        if (!component.IsShown) return;
        var style = StyleOf(component, parent);
        var fills = component.Style.Get(component.StateSpecifier, "bg-fill", true);
        var textBackground = !fills && style.Background != parent.Background ? style.Background : null;
        var surface = new ComponentSurface(frame, component.ActualRect, component.VisibleRect, style, textBackground, component.Style);
        if (fills) surface.Fill(0, 0, surface.Width, surface.Height, style.Background!.Value);
        component.Draw(deltaTicks, surface);
        foreach (var child in component.VisibleChildren) Draw(child, style);
    }

    private static TextStyle StyleOf(TuiComponent component, TextStyle parent)
    {
        var specifier = component.StateSpecifier;
        return new TextStyle(
            component.Style.Get(specifier, "fg", parent.Foreground!.Value),
            component.Style.Get(specifier, "bg", parent.Background!.Value),
            component.Style.Get(specifier, "w", TextWeight.Normal));
    }
}
