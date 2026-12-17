using Lantern.Tui.Styling;

namespace Lantern.Tui.Formatting;

public readonly record struct TextSpan(string Text, TextStyle Style = default)
{
    public TextSpan(string text, Color? foreground, TextWeight? weight = null, Color? background = null) : this(text, new TextStyle(foreground, background, weight)) { }

    public TextSpan(string text, string specifier) : this(text) => Specifier = specifier;

    public string? Specifier { get; init; }
    public bool Decoration { get; init; }
    public string? Full { get; init; }

    public static TextSpan Decor(string text, Color? foreground = null, TextWeight? weight = null, Color? background = null) => new(text, foreground, weight, background) { Decoration = true };

    public static TextSpan Decor(string text, string specifier) => new(text, specifier) { Decoration = true };

    public static TextSpan Clip(string text, int width, TextStyle style = default)
    {
        var clipped = Cells.Clip(text, width);
        if (clipped == text) return new(text, style);
        return new(clipped, style) { Full = clipped.Length > 0 ? text : null };
    }

    public static TextSpan Clip(string text, int width, string specifier) => Clip(text, width) with { Specifier = specifier };
}
