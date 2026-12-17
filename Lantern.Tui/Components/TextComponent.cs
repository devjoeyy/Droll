using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public abstract class TextComponent : TuiComponent
{
    protected TextComponent() { }
    protected TextComponent(string id, string style) : base(id, style) { }

    public string Text { get; set; } = "";
    protected virtual string ShownText => Text;

    public override int MeasureWidth(int available) => Cells.WidestLine(ShownText);
    public override int MeasureHeight(int width) => Math.Max(1, TextLayout.Wrap(ShownText, width).Count);

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var rows = TextLayout.Wrap(ShownText, surface.Width);
        for (var y = 0; y < rows.Count; y++) surface.DrawText(0, y, rows[y]);
    }
}
