using Lantern.Tui.Styling;

namespace Lantern.Tui.Formatting;

public record TextLine(IReadOnlyList<TextSpan> Spans, Color? Fill = null)
{
    public static readonly TextLine Empty = new([]);
    public TextLine(string text, Color? foreground = null, TextWeight? weight = null) : this([new TextSpan(text, foreground, weight)]) { }

    public TextLine(string text, string specifier) : this([new TextSpan(text, specifier)]) { }

    public string? Specifier { get; init; }
    public bool Decoration { get; init; }
    public string? Continues { get; init; }

    public static TextLine Decor(string text, Color? foreground = null, TextWeight? weight = null) => new(text, foreground, weight) { Decoration = true };

    public static TextLine Decor(string text, string specifier) => new(text, specifier) { Decoration = true };

    public string Text => string.Concat(Spans.Select(s => s.Text));
    public int Width => Spans.Sum(s => Cells.Of(s.Text));
}
