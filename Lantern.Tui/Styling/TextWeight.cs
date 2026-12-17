namespace Lantern.Tui.Styling;

[Flags]
public enum TextWeight
{
    Normal = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
    Inverse = 8,
    Hidden = 16,
    Strikethrough = 32,
    Dim = 64,
    Blink = 128
}
