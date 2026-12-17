using Lantern.Tui.Formatting;
using Lantern.Tui.Styling;
using System.Text;

namespace Lantern.Tui.Rendering;

internal class ComponentSurface(ScreenBuffer frame, Rect area, Rect visible, TextStyle style, Color? textBackground, DrawStyle specifiers) : IDrawSurface
{
    public int Width => area.Width;
    public int Height => area.Height;
    public TextStyle Style => style;
    public TextStyle StyleOf(string? specifier) => string.IsNullOrEmpty(specifier) ? default : specifiers.GetText(specifier);

    public void SetCursor(int x, int y)
    {
        var position = new Point(area.X + x, area.Y + y);
        frame.Cursor = visible.Contains(position.X, position.Y) ? position : null;
    }

    public int DrawText(int x, int y, string text, TextStyle textStyle = default)
    {
        var row = area.Y + y;
        if (row < visible.Y || row >= visible.Y + visible.Height) return x + Cells.Of(text);
        var foreground = textStyle.Foreground ?? style.Foreground!.Value;
        var background = textStyle.Background ?? textBackground;
        var weight = textStyle.Weight ?? style.Weight!.Value;
        var right = visible.X + visible.Width;
        foreach (var rune in text.EnumerateRunes())
        {
            var cells = Cells.Of(rune);
            if (cells == 0) continue;
            var column = area.X + x;
            x += cells;
            if (column >= visible.X && column + cells <= right) frame.Set(column, row, Harmless(rune), cells, foreground, background, weight);
        }
        return x;
    }

    private static Rune Harmless(Rune rune)
    {
        if (Rune.IsControl(rune)) return new Rune(' ');
        return Cells.ChangesDirection(rune) ? Rune.ReplacementChar : rune;
    }

    public void Fill(int x, int y, int width, int height, Color background)
    {
        var filled = new Rect(area.X + x, area.Y + y, width, height).Intersect(visible);
        for (var row = filled.Y; row < filled.Y + filled.Height; row++)
            for (var column = filled.X; column < filled.X + filled.Width; column++)
                frame.Set(column, row, new Rune(' '), 1, style.Foreground!.Value, background, TextWeight.Normal);
    }

    public void Restyle(int x, int y, int width, TextStyle changes)
    {
        var restyled = new Rect(area.X + x, area.Y + y, width, 1).Intersect(visible);
        if (restyled.IsEmpty) return;
        for (var column = restyled.X; column < restyled.X + restyled.Width; column++) frame.Restyle(column, restyled.Y, changes);
    }
}
