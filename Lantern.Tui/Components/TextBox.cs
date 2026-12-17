using Lantern.Tui.Eventing;
using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class TextBox : TextBoxBase
{
    private readonly FollowingScrollPosition _scroll = new();

    public TextBox() : this(Guid.NewGuid().ToString()) { }
    public TextBox(string id, string style = "") : base(id, style) => Editor.OnCursorSet = _scroll.FollowAgain;

    protected override Point Scrolled => new(0, _scroll.Offset);

    protected override List<TextLine> RowsOf(string text, int width) => TextLayout.Wrap([new TextSpan(text)], width, keepLastBreak: true);

    protected override void LayoutChildren(Rect area)
    {
        var rows = Rows(area.Width);
        _scroll.Resize(rows.Lines.Count, area.Height);
        _scroll.Follow(rows.Map[Cursor].Row, 1);
    }

    protected override bool TryEdit(KeyEvent keyEvent)
    {
        var shift = keyEvent.Key.Modifiers.HasFlag(ConsoleModifiers.Shift);
        var alt = keyEvent.Key.Modifiers.HasFlag(ConsoleModifiers.Alt);
        var isLineBreak = keyEvent.Key.Key == ConsoleKey.Enter && (shift || alt || keyEvent.Pasted);
        if (!isLineBreak) return base.TryEdit(keyEvent);
        Insert("\n");
        return true;
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        var scrolls = mouseEvent.Action == MouseAction.Wheel && _scroll.CanScroll;
        if (!scrolls)
        {
            base.OnMouse(mouseEvent);
            return;
        }
        _scroll.ScrollBy(mouseEvent.Wheel);
        mouseEvent.Handled = true;
    }
}
