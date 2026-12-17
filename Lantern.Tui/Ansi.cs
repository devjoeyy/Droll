using Lantern.Tui.Styling;
using System.Text;

namespace Lantern.Tui;

public static class Ansi
{
    public const string Esc = "\u001b";
    public const string Csi = "\u001b[";
    public const string Osc = "\u001b]";

    public const string Bold = Csi + "1m";
    public const string Dim = Csi + "2m";
    public const string Italic = Csi + "3m";
    public const string Underline = Csi + "4m";
    public const string Blink = Csi + "5m";
    public const string Inverse = Csi + "7m";
    public const string Hidden = Csi + "8m";
    public const string Strikethrough = Csi + "9m";

    public const string Normal = Csi + "0m";

    public const string ClearScreen = Csi + "2J";
    public const string EnterAltScreen = Csi + "?1049h";
    public const string ExitAltScreen = Csi + "?1049l";
    public const string AutowrapOn = Csi + "?7h";
    public const string AutowrapOff = Csi + "?7l";

    public const string ShowCursor = Csi + "?25h";
    public const string HideCursor = Csi + "?25l";
    public const string BeginSynchronizedUpdate = Csi + "?2026h";
    public const string EndSynchronizedUpdate = Csi + "?2026l";

    public const string MouseOn = Csi + "?1000h" + Csi + "?1002h" + Csi + "?1003h" + Csi + "?1006h";
    public const string MouseOff = Csi + "?1006l" + Csi + "?1003l" + Csi + "?1002l" + Csi + "?1000l";

    public const string CursorBlinkingBar = Csi + "5 q";
    public const string CursorDefaultShape = Csi + "0 q";

    public static string MoveTo(int x, int y) => $"{Csi}{y + 1};{x + 1}H";

    public static string Fg(byte color) => $"{Csi}38;5;{color}m";
    public static string Bg(byte color) => $"{Csi}48;5;{color}m";

    public static string Fg(byte r, byte g, byte b) => $"{Csi}38;2;{r};{g};{b}m";
    public static string Bg(byte r, byte g, byte b) => $"{Csi}48;2;{r};{g};{b}m";

    public static string Fg(Color color) => Fg(color.R, color.G, color.B);
    public static string Bg(Color color) => Bg(color.R, color.G, color.B);

    public static string SetWeight(TextWeight weight)
    {
        var result = Normal;
        if (weight.HasFlag(TextWeight.Bold)) result += Bold;
        if (weight.HasFlag(TextWeight.Dim)) result += Dim;
        if (weight.HasFlag(TextWeight.Italic)) result += Italic;
        if (weight.HasFlag(TextWeight.Underline)) result += Underline;
        if (weight.HasFlag(TextWeight.Inverse)) result += Inverse;
        if (weight.HasFlag(TextWeight.Strikethrough)) result += Strikethrough;
        if (weight.HasFlag(TextWeight.Blink)) result += Blink;
        if (weight.HasFlag(TextWeight.Hidden)) result += Hidden;
        return result;
    }

    public static string SetTitle(string title) => $"{Osc}0;{title}\u0007";
    public static string CopyToClipboard(string text) => $"{Osc}52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\u0007";
}
