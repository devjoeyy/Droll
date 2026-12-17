using System.Diagnostics;

namespace Droll.Client.Tui;

public static class Activity
{
    private const string Frames = "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏";
    private static long Tick => Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 10);

    public static char Spinner() => Frames[(int)(Tick % Frames.Length)];

    public static int Shine(IDrawSurface surface, int x, int y, string text)
    {
        var (dark, bright) = (surface.ColorOf("dark"), surface.ColorOf("light"));
        for (var i = 0; i < text.Length; i += 2)
        {
            var light = 0.5 + 0.5 * Math.Sin(i * 0.35 - Tick * 0.35);
            x = surface.DrawText(x, y, text[i..Math.Min(i + 2, text.Length)], Color.Mix(dark, bright, light));
        }
        return x;
    }
}
