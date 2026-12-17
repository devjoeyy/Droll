using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

internal static class Border
{
    private record Box(char TopLeft, char TopRight, char BottomLeft, char BottomRight, char Horizontal, char Vertical);

    private static readonly Box Single = new('┌', '┐', '└', '┘', '─', '│');
    private static readonly Box Double = new('╔', '╗', '╚', '╝', '═', '║');
    private static readonly Box Rounded = new('╭', '╮', '╰', '╯', '─', '│');
    private static readonly Box Ascii = new('+', '+', '+', '+', '-', '|');

    private const int AroundTitle = 6;

    public static int WidthOfTitle(string title) => title.Length == 0 ? 0 : Cells.Of(title) + AroundTitle;

    public static void Draw(IDrawSurface surface, DrawStyle style, string specifier, string title)
    {
        if (surface.Width < 2 || surface.Height < 2) return;
        var box = BoxOf(style.Get(specifier, "border", BorderStyle.Ascii));
        var edge = new TextStyle(
            style.Get(specifier, "fg-border", surface.Style.Foreground!.Value),
            style.Get(specifier, "bg-border", surface.Style.Background!.Value));

        var right = surface.Width - 1;
        var bottom = surface.Height - 1;
        var horizontal = new string(box.Horizontal, surface.Width - 2);
        var vertical = box.Vertical.ToString();
        surface.DrawText(0, 0, $"{box.TopLeft}{horizontal}{box.TopRight}", edge);
        for (var y = 1; y < bottom; y++)
        {
            surface.DrawText(0, y, vertical, edge);
            surface.DrawText(right, y, vertical, edge);
        }
        surface.DrawText(0, bottom, $"{box.BottomLeft}{horizontal}{box.BottomRight}", edge);

        var roomForTitle = surface.Width - AroundTitle;
        if (title.Length > 0 && roomForTitle > 0) surface.DrawText(2, 0, $" {Cells.Clip(title, roomForTitle)} ", edge);
    }

    private static Box BoxOf(BorderStyle style) => style switch
    {
        BorderStyle.Single => Single,
        BorderStyle.Double => Double,
        BorderStyle.Rounded => Rounded,
        _ => Ascii
    };
}
