namespace Lantern.Tui.Formatting;

internal class TextEditor
{
    private int? _otherEndOfSelection;

    public string Text { get; private set; } = "";
    public Action? OnCursorSet { get; set; }
    public int Cursor
    {
        get;
        private set
        {
            field = value;
            OnCursorSet?.Invoke();
        }
    }
    public TextRange Selection => new(Math.Min(Cursor, _otherEndOfSelection ?? Cursor), Math.Max(Cursor, _otherEndOfSelection ?? Cursor));
    public bool HasSelection => !Selection.IsEmpty;
    public string SelectedText => Text[Selection.Start..Selection.End];

    public void SetText(string text)
    {
        Text = WithSimpleLineBreaks(text);
        MoveTo(Text.Length);
    }

    public void MoveTo(int index, bool extendSelection = false)
    {
        _otherEndOfSelection = extendSelection ? _otherEndOfSelection ?? Cursor : null;
        index = Math.Clamp(index, 0, Text.Length);
        Cursor = IsInsideCharacter(index) ? index - 1 : index;
    }

    public void Select(int anchor, int cursor)
    {
        _otherEndOfSelection = anchor;
        Cursor = cursor;
    }

    public void SelectAll() => Select(0, Text.Length);
    public void Deselect() => _otherEndOfSelection = null;

    public void Replace(TextRange range, string replacement)
    {
        replacement = WithSimpleLineBreaks(replacement);
        Text = string.Concat(Text.AsSpan(0, range.Start), replacement, Text.AsSpan(range.End));
        _otherEndOfSelection = null;
        Cursor = range.Start + replacement.Length;
    }

    public int PreviousCharacter()
    {
        if (Cursor == 0) return 0;
        return IsInsideCharacter(Cursor - 1) ? Cursor - 2 : Cursor - 1;
    }

    public int NextCharacter()
    {
        if (Cursor == Text.Length) return Cursor;
        return IsInsideCharacter(Cursor + 1) ? Cursor + 2 : Cursor + 1;
    }

    public int PreviousWord() => Words.PreviousStart(Text, Cursor);
    public int NextWord() => Words.NextStart(Text, Cursor);
    public TextRange Line() => Words.LineAt(Text, Cursor);

    private bool IsInsideCharacter(int index) => index > 0 && index < Text.Length && char.IsSurrogatePair(Text[index - 1], Text[index]);

    private static string WithSimpleLineBreaks(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}
