using Lantern.Tui.Eventing;
using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public abstract class TextBoxBase : TuiComponent
{
    protected const int RoomForCursor = 1;

    private TextRows _rows = new("", 0, []);
    private MouseDrag? _drag;

    protected TextBoxBase() { }
    protected TextBoxBase(string id, string style) : base(id, style) { }

    private protected TextEditor Editor { get; } = new();
    protected abstract Point Scrolled { get; }
    protected abstract List<TextLine> RowsOf(string text, int width);

    public string Text { get => Editor.Text; set => Editor.SetText(value); }
    public string Placeholder { get; set; } = "";
    public Action<string>? OnSubmitted { get; set; }
    public Action? OnChanged { get; set; }
    public override bool CanFocus => true;

    public int Cursor { get => Editor.Cursor; set => Editor.MoveTo(value); }
    public TextRange Selection => Editor.Selection;
    public override string? SelectedText => Focused && Editor.HasSelection ? Editor.SelectedText : null;
    public override void Deselect() => Editor.Deselect();
    public void SelectAll() => Editor.SelectAll();

    public override int MeasureHeight(int width) => Rows(width).Lines.Count;

    public override void Update(int deltaTicks)
    {
        if (_drag != null && _drag.ScrollsOn(deltaTicks, ActualRect.Width, ActualRect.Height)) DragTo(_drag.Pointer);
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        if (Text.Length == 0) DrawPlaceholder(surface);
        var rows = Rows(surface.Width);
        for (var y = 0; y < surface.Height && Scrolled.Y + y < rows.Lines.Count; y++) surface.DrawLine(-Scrolled.X, y, rows.Lines[Scrolled.Y + y]);
        if (SelectedText != null) surface.DrawSelection(rows.Map, Selection, Style.GetText("selection", LineView.DefaultSelection), Scrolled);
        if (Focused && Enabled) DrawCursor(surface, rows.Map[Cursor]);
    }

    private void DrawPlaceholder(IDrawSurface surface)
    {
        var rows = RowsOf(Placeholder, surface.Width);
        for (var y = 0; y < rows.Count; y++) surface.DrawText(0, y, rows[y].Text, "placeholder");
    }

    private void DrawCursor(IDrawSurface surface, TextMap.Place place) => surface.SetCursor(Math.Min(place.Column - Scrolled.X, surface.Width - 1), place.Row - Scrolled.Y);

    private protected TextRows Rows(int width)
    {
        var room = Math.Max(1, width - RoomForCursor);
        if (_rows.Text != Text || _rows.Width != room) _rows = new TextRows(Text, room, RowsOf(Text, room));
        return _rows;
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        switch (mouseEvent.Action)
        {
            case MouseAction.Press when mouseEvent.Button == MouseButton.Left: StartDrag(mouseEvent); break;
            case MouseAction.Press when mouseEvent.Button == MouseButton.Right: Paste(); break;
            case MouseAction.Drag when _drag != null: DragTo(new Point(mouseEvent.X, mouseEvent.Y)); break;
            case MouseAction.Release when _drag != null: _drag = null; break;
            default: return;
        }
        mouseEvent.Handled = true;
    }

    private void StartDrag(MouseEvent press)
    {
        var pointer = new Point(press.X, press.Y);
        var pressed = TextAt(pointer, press.Clicks);
        _drag = new MouseDrag(pointer, press.Clicks, pressed);
        if (press.Clicks > 1) Editor.Select(pressed.Start, pressed.End);
        else Editor.MoveTo(pressed.Start);
    }

    private void DragTo(Point pointer)
    {
        if (_drag == null || (!Editor.HasSelection && pointer == _drag.Pointer)) return;
        _drag.MoveTo(pointer);
        var oneCellOutsideAtMost = new Point(Math.Clamp(pointer.X, -1, ActualRect.Width), Math.Clamp(pointer.Y, -1, ActualRect.Height));
        var pointed = TextAt(oneCellOutsideAtMost, _drag.Clicks);
        var pressed = _drag.Pressed;
        if (pointed.Start < pressed.Start) Editor.Select(pressed.End, pointed.Start);
        else Editor.Select(pressed.Start, Math.Max(pointed.End, pressed.End));
    }

    private TextRange TextAt(Point pointer, int clicks)
    {
        var map = Rows(ActualRect.Width).Map;
        var lastRow = map[Text.Length].Row;
        var row = Math.Clamp(Scrolled.Y + pointer.Y, 0, lastRow);
        var index = map.IndexAt(Scrolled.X + pointer.X, row, out var onText);
        return map.SelectedByClicks(index, onText, clicks);
    }

    public override void OnFocusedKeyPressed(KeyEvent keyEvent) => keyEvent.Handled = TryMove(keyEvent.Key) || TryEdit(keyEvent);

    private bool TryMove(ConsoleKeyInfo key)
    {
        var control = key.Modifiers.HasFlag(ConsoleModifiers.Control);
        var shift = key.Modifiers.HasFlag(ConsoleModifiers.Shift);
        var leavesSelection = Editor.HasSelection && !shift && !control;
        switch (key.Key)
        {
            case ConsoleKey.LeftArrow when leavesSelection: Editor.MoveTo(Selection.Start); return true;
            case ConsoleKey.RightArrow when leavesSelection: Editor.MoveTo(Selection.End); return true;
            case ConsoleKey.LeftArrow: Editor.MoveTo(control ? Editor.PreviousWord() : Editor.PreviousCharacter(), shift); return true;
            case ConsoleKey.RightArrow: Editor.MoveTo(control ? Editor.NextWord() : Editor.NextCharacter(), shift); return true;
            case ConsoleKey.Home: Editor.MoveTo(control ? 0 : Editor.Line().Start, shift); return true;
            case ConsoleKey.End: Editor.MoveTo(control ? Text.Length : Editor.Line().End, shift); return true;
            case ConsoleKey.UpArrow: return TryMoveByRow(-1, shift);
            case ConsoleKey.DownArrow: return TryMoveByRow(1, shift);
            default: return false;
        }
    }

    private bool TryMoveByRow(int direction, bool shift)
    {
        var map = Rows(ActualRect.Width).Map;
        var place = map[Cursor];
        var row = place.Row + direction;
        var rowExists = row >= 0 && row <= map[Text.Length].Row;
        if (rowExists) Editor.MoveTo(map.IndexInRow(place.Column, row), shift);
        else if (shift || Editor.HasSelection) Editor.MoveTo(direction < 0 ? 0 : Text.Length, shift);
        else return false;
        return true;
    }

    protected virtual bool TryEdit(KeyEvent keyEvent)
    {
        var key = keyEvent.Key;
        var control = key.Modifiers.HasFlag(ConsoleModifiers.Control);
        var alt = key.Modifiers.HasFlag(ConsoleModifiers.Alt);
        var isShortcut = control && !alt;
        var isText = !char.IsControl(key.KeyChar) && control == alt;
        switch (key.Key)
        {
            case ConsoleKey.Backspace: Delete(control ? Editor.PreviousWord() : Editor.PreviousCharacter(), Cursor); return true;
            case ConsoleKey.Delete: Delete(Cursor, control ? Editor.NextWord() : Editor.NextCharacter()); return true;
            case ConsoleKey.Enter: OnSubmitted?.Invoke(Text); return true;
            case ConsoleKey.A when isShortcut: SelectAll(); return true;
            case ConsoleKey.V when isShortcut: Paste(); return true;
            case ConsoleKey.X when isShortcut: Cut(); return true;
            default:
                if (isText) Replace(Selection, key.KeyChar.ToString());
                return isText;
        }
    }

    private void Delete(int start, int end) => Replace(Editor.HasSelection ? Selection : new TextRange(start, end), "");

    public virtual void Insert(string text) => Replace(Selection, string.Concat(text.ReplaceLineEndings("\n").Where(c => !char.IsControl(c) || c is '\n' or '\t')));

    public void Paste()
    {
        var text = Clipboard.GetText();
        if (!string.IsNullOrEmpty(text)) Insert(text);
    }

    private void Cut()
    {
        if (!Editor.HasSelection) return;
        Clipboard.SetText(Editor.SelectedText);
        Replace(Selection, "");
    }

    private void Replace(TextRange range, string replacement)
    {
        if (range.IsEmpty && replacement.Length == 0) return;
        Editor.Replace(range, replacement);
        OnChanged?.Invoke();
    }

    private protected class TextRows(string text, int width, List<TextLine> lines)
    {
        public string Text => text;
        public int Width => width;
        public List<TextLine> Lines => lines;
        public TextMap Map => field ??= new TextMap(Lines, 0);
    }

    private class MouseDrag(Point pointer, int clicks, TextRange pressed)
    {
        private static readonly long TicksPerCell = TimeSpan.FromMilliseconds(60).Ticks;
        private long _ticksOutside;

        public Point Pointer { get; private set; } = pointer;
        public int Clicks => clicks;
        public TextRange Pressed => pressed;

        public void MoveTo(Point pointer)
        {
            Pointer = pointer;
            _ticksOutside = 0;
        }

        public bool ScrollsOn(int deltaTicks, int width, int height)
        {
            var outside = !new Rect(0, 0, width, height).Contains(Pointer.X, Pointer.Y);
            if (outside) _ticksOutside += deltaTicks;
            return outside && _ticksOutside >= TicksPerCell;
        }
    }
}
