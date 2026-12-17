namespace Lantern.Tui.Styling;

public readonly record struct TextStyle(Color? Foreground = null, Color? Background = null, TextWeight? Weight = null)
{
    public TextStyle Or(TextStyle other) => new(Foreground ?? other.Foreground, Background ?? other.Background, Weight ?? other.Weight);
    public TextStyle With(TextWeight weight) => this with { Weight = (Weight ?? TextWeight.Normal) | weight };
}
