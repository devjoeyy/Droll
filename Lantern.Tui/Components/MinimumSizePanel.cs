using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class MinimumSizePanel(string id, string style, int width, int height, TuiComponent child) : TuiComponent(id, style)
{
    public override List<TuiComponent> VisibleChildren { get; } = [child];

    protected override void LayoutChildren(Rect area)
    {
        if (area.Width >= width && area.Height >= height) base.LayoutChildren(area);
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        if (child.IsShown) return;
        surface.DrawText(1, 1, "Please make the window larger.", Style.GetText("title"));
        surface.DrawText(1, 2, $"It is {surface.Width} x {surface.Height} and has to be at least {width} x {height}.", Style.GetText("detail"));
    }
}
