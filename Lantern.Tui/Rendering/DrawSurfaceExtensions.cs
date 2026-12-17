using Lantern.Tui.Formatting;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Rendering;

public static class DrawSurfaceExtensions
{
    public static int DrawText(this IDrawSurface surface, int x, int y, string text, Color? foreground, TextWeight? weight = null, Color? background = null) =>
        surface.DrawText(x, y, text, new TextStyle(foreground, background, weight));

    public static Color ColorOf(this IDrawSurface surface, string specifier) => surface.StyleOf(specifier).Foreground ?? surface.Style.Foreground!.Value;

    public static int DrawText(this IDrawSurface surface, int x, int y, string text, string specifier) => surface.DrawText(x, y, text, surface.StyleOf(specifier));

    public static void DrawTextRight(this IDrawSurface surface, int y, string text, Color? foreground = null, TextWeight? weight = null) =>
        surface.DrawText(Math.Max(0, surface.Width - Cells.Of(text)), y, text, foreground, weight);
    public static void DrawTextRight(this IDrawSurface surface, int y, string text, string specifier) =>
        surface.DrawText(Math.Max(0, surface.Width - Cells.Of(text)), y, text, specifier);

    public static void DrawLine(this IDrawSurface surface, int x, int y, TextLine line)
    {
        var row = surface.StyleOf(line.Specifier);
        var fill = line.Fill ?? row.Background;
        if (fill != null) surface.Fill(x, y, surface.Width - x, 1, fill.Value);
        row = row with { Background = null };
        foreach (var span in line.Spans) x = surface.DrawText(x, y, span.Text, span.Style.Or(surface.StyleOf(span.Specifier)).Or(row));
    }

    public static void DrawGauge(this IDrawSurface surface, int x, int y, int width, double share, string specifier = "gauge")
    {
        if (width <= 0) return;
        const string Partial = " ▏▎▍▌▋▊▉";
        var eighths = (int)Math.Round(Math.Clamp(share, 0, 1) * width * 8);
        var bar = new string('█', eighths / 8) + (eighths % 8 > 0 ? Partial[eighths % 8] : "");
        surface.DrawText(x, y, bar.PadRight(width), specifier);
    }

    internal static void DrawSelection(this IDrawSurface surface, TextMap map, TextRange selected, TextStyle style, Point scrolled = default)
    {
        var end = Math.Min(selected.End, map.Text.Length);
        for (var i = selected.Start; i < end; i = map.Next(i))
        {
            var place = map[i];
            var isLineBreak = map.Text[i] == '\n';
            surface.Restyle(place.Column - scrolled.X, place.Row - scrolled.Y, isLineBreak ? 1 : place.Width, style);
        }
    }
}
