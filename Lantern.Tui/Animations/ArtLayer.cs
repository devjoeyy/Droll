using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;
using System.Text;

namespace Lantern.Tui.Animations;

public class ArtLayer : AnimationLayer
{
    protected readonly record struct Symbol(int Column, int Row, string Text);

    private readonly List<Symbol> _symbols = [];

    public ArtLayer(params string[] lines)
    {
        Width = lines.Select(Cells.Of).DefaultIfEmpty(0).Max();
        for (var row = 0; row < lines.Length; row++) AddSymbols(lines[row], row);
    }

    public int Top { get; set; }
    protected int Width { get; }

    public override void Draw(IDrawSurface surface, double time)
    {
        var style = surface.StyleOf("art");
        DrawSymbols(surface, _ => style);
    }

    protected void DrawSymbols(IDrawSurface surface, Func<Symbol, TextStyle> styleOf)
    {
        var left = Math.Max(0, (surface.Width - Width) / 2);
        foreach (var symbol in _symbols) surface.DrawText(left + symbol.Column, Top + symbol.Row, symbol.Text, styleOf(symbol));
    }

    private void AddSymbols(string line, int row)
    {
        var column = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune)) _symbols.Add(new Symbol(column, row, rune.ToString()));
            column += Cells.Of(rune);
        }
    }
}
