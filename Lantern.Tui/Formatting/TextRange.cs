namespace Lantern.Tui.Formatting;

public readonly record struct TextRange(int Start, int End)
{
    public bool IsEmpty => Start >= End;
}
