using System.Globalization;

namespace Lantern.Tui.Formatting;

internal static class Words
{
    private enum Kind { Break, Space, Word, Other }

    private static Kind Of(char c) => c switch
    {
        '\n' => Kind.Break,
        '_' => Kind.Word,
        _ when char.IsWhiteSpace(c) => Kind.Space,
        _ when char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark => Kind.Word,
        _ => Kind.Other
    };

    public static TextRange WordAt(string text, int index)
    {
        if (index >= text.Length || text[index] == '\n') return new TextRange(index, index);
        var kind = Of(text[index]);
        var start = index;
        var end = index + 1;
        while (start > 0 && Of(text[start - 1]) == kind) start--;
        while (end < text.Length && Of(text[end]) == kind) end++;
        return new TextRange(start, end);
    }

    public static TextRange LineAt(string text, int index)
    {
        var start = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
        var end = text.IndexOf('\n', index);
        return new TextRange(start, end < 0 ? text.Length : end);
    }

    public static int NextStart(string text, int index)
    {
        if (index >= text.Length) return text.Length;
        var end = text[index] == '\n' ? index + 1 : WordAt(text, index).End;
        while (end < text.Length && Of(text[end]) == Kind.Space) end++;
        return end;
    }

    public static int PreviousStart(string text, int index)
    {
        while (index > 0 && Of(text[index - 1]) == Kind.Space) index--;
        return index == 0 ? 0 : text[index - 1] == '\n' ? index - 1 : WordAt(text, index - 1).Start;
    }
}
