using Lantern.Tui.Platform;

namespace Lantern.Tui;

public static class Clipboard
{
    public static IClipboard Current { get; set; } = new SystemClipboard();

    public static void SetText(string text) => Current.SetText(text);
    public static string? GetText() => Current.GetText();
}
