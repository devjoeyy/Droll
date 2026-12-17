using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class Canvas(Action<IDrawSurface> draw, string style = "") : TuiComponent("", style)
{
    public int Rows { get; set; } = 1;
    public override int MeasureHeight(int width) => Rows;

    public override void Draw(int deltaTicks, IDrawSurface surface) => draw(surface);
}
