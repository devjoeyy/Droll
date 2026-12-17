using Lantern.Tui.Eventing;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public abstract class ScrollPanelBase : TuiComponent
{
    private readonly ScrollPosition _scroll = new();
    private bool _scrollToEndOnLayout;
    private readonly ScrollBar _scrollBar = new();
    private TuiComponent? _childWithFocus;

    protected ScrollPanelBase() { }
    protected ScrollPanelBase(string id, string style = "") : base(id, style) { }

    public override List<TuiComponent> VisibleChildren { get; } = [];
    public int Spacing { get; set; }
    public bool ShowScrollBar { get; set; } = true;
    public override bool CanFocus => true;

    public int RowsBelow => _scroll.OffsetAtEnd - _scroll.Offset;

    protected virtual int SpacingBetween(TuiComponent previous, TuiComponent next, int width) => Spacing;

    public void ScrollBy(int rows)
    {
        _scrollToEndOnLayout = false;
        _scroll.ScrollBy(rows);
    }

    public void ScrollPage(int direction) => ScrollBy(direction * Math.Max(1, ActualRect.Height - 2));
    public void ScrollToStart() => ScrollBy(-_scroll.Offset);
    public void ScrollToEnd()
    {
        _scroll.ScrollToEnd();
        _scrollToEndOnLayout = true;
    }

    public void ScrollTo(TuiComponent child, int row)
    {
        var position = Positions(ContentWidth(ActualRect.Width)).Find(p => p.Child == child);
        if (position.Child == null) return;
        _scrollToEndOnLayout = false;
        _scroll.Show(position.Y + row, 1);
    }

    private int ReservedBarWidth => ShowScrollBar ? 2 : 0;
    private int ContentWidth(int width) => Math.Max(0, width - ReservedBarWidth);

    public override int MeasureWidth(int available) => ReservedBarWidth + base.MeasureWidth(ContentWidth(available));

    public override int MeasureHeight(int width) => HeightOf(Positions(ContentWidth(width)));

    private readonly record struct Position(TuiComponent Child, int Y, int Height);

    private List<Position> Positions(int width)
    {
        var positions = new List<Position>();
        foreach (var child in VisibleChildren)
        {
            var height = child.MeasureHeight(width);
            if (height <= 0) continue;
            var y = positions.Count == 0 ? 0 : HeightOf(positions) + SpacingBetween(positions[^1].Child, child, width);
            positions.Add(new Position(child, y, height));
        }
        return positions;
    }

    private static int HeightOf(List<Position> positions) => positions.Count == 0 ? 0 : positions[^1].Y + positions[^1].Height;

    protected override void LayoutChildren(Rect area)
    {
        var width = ContentWidth(area.Width);
        var positions = Positions(width);
        var contentHeight = HeightOf(positions);
        _scroll.Resize(contentHeight, area.Height);
        if (_scrollToEndOnLayout) _scroll.ScrollToEnd();
        _scrollToEndOnLayout = false;
        ScrollToNewFocus(positions);
        _scrollBar.Update(_scroll.Offset, contentHeight, area.Height);
        foreach (var position in positions) position.Child.Layout(new Rect(area.X, area.Y + position.Y - _scroll.Offset, width, position.Height));
    }

    private void ScrollToNewFocus(List<Position> positions)
    {
        var focused = positions.Find(p => p.Child.ChildFocused);
        if (focused.Child == _childWithFocus) return;
        _childWithFocus = focused.Child;
        if (_childWithFocus != null) _scroll.Show(focused.Y, focused.Height);
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var column = surface.Width - 1;
        if (ShowScrollBar && _scrollBar.CanScroll) _scrollBar.Draw(surface, column, hovered: Pointer?.X == column);
    }

    public override void OnFocusedKeyPressed(KeyEvent keyEvent)
    {
        switch (keyEvent.Key.Key)
        {
            case ConsoleKey.UpArrow: ScrollBy(-1); break;
            case ConsoleKey.DownArrow: ScrollBy(1); break;
            case ConsoleKey.PageUp: ScrollPage(-1); break;
            case ConsoleKey.PageDown: ScrollPage(1); break;
            case ConsoleKey.Home: ScrollToStart(); break;
            case ConsoleKey.End: ScrollToEnd(); break;
            default: return;
        }
        keyEvent.Handled = true;
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        var isOnBar = ShowScrollBar && _scrollBar.CanScroll && mouseEvent.X == ActualRect.Width - 1;
        switch (mouseEvent.Action)
        {
            case MouseAction.Wheel when _scroll.CanScroll: ScrollBy(mouseEvent.Wheel); break;
            case MouseAction.Press when mouseEvent.IsClick && isOnBar:
                _scrollBar.Grab(mouseEvent.Y);
                FollowScrollBar(mouseEvent.Y);
                break;
            case MouseAction.Drag when _scrollBar.Dragging: FollowScrollBar(mouseEvent.Y); break;
            case MouseAction.Release: _scrollBar.Release(); return;
            default: return;
        }
        mouseEvent.Handled = true;
    }

    private void FollowScrollBar(int y) => ScrollBy(_scrollBar.PositionAt(y) - _scroll.Offset);
}
