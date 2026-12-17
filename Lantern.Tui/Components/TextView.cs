using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class TextView(Func<int, IEnumerable<TextLine>> render, string style = "") : LineView("", style)
{
    protected override IEnumerable<TextLine> Render(int width) => render(width);

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        base.Draw(deltaTicks, surface);
        Invalidate();
    }
}
