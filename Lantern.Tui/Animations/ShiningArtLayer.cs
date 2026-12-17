using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Animations;

public class ShiningArtLayer(params string[] lines) : ArtLayer(lines)
{
    private const int ColumnsPerColor = 2;
    private const double LightSpeed = 0.7;
    private const double LightWaves = 5;
    private const double LightSlant = 0.25;

    public override void Draw(IDrawSurface surface, double time)
    {
        var left = surface.ColorOf("left");
        var right = surface.ColorOf("right");
        var light = surface.ColorOf("light");
        DrawSymbols(surface, symbol =>
        {
            var column = symbol.Column - symbol.Column % ColumnsPerColor;
            var position = (double)column / Width;
            var brightness = 0.5 + 0.5 * Math.Sin(position * LightWaves - time * LightSpeed + symbol.Row * LightSlant);
            return new TextStyle(Color.Mix(Color.Mix(left, right, position), light, brightness));
        });
    }
}
