using Lantern.Tui.Components;
using Lantern.Tui.Eventing;
using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Interaction;

internal class TextSelection(VisualTree tree)
{
    private readonly record struct Caret(LineView View, int Index);
    private readonly record struct CaretRange(Caret From, Caret To);

    private const int RowsPerSecondAndRowOutside = 12;
    private TuiComponent? _scope;
    private CaretRange _pressed;
    private CaretRange? _carets;
    private List<LineView> _marked = [];
    private Point _pointer;
    private int _clicks;
    private double _scrolled;

    public bool Dragging { get; private set; }
    public bool Exists => _carets != null && _carets.Value.From != _carets.Value.To;
    public bool Active => _carets != null;

    public void Start(IReadOnlyList<TuiComponent> path, int x, int y, int clicks)
    {
        Clear();
        _scope = path.FirstOrDefault(c => c is ScrollPanelBase) ?? path.FirstOrDefault(c => c is LineView);
        if (_scope == null) return;
        _pointer = new Point(x, y);
        _clicks = clicks;
        var pressed = At(_pointer);
        if (pressed == null) return;
        Dragging = true;
        _pressed = pressed.Value;
        if (clicks > 1) Select(_pressed.From, _pressed.To);
    }

    public void DragTo(int x, int y)
    {
        var pointer = new Point(x, y);
        if (_pointer == pointer && !Exists) return;
        _pointer = pointer;
        Follow();
    }

    public void EndDrag()
    {
        if (!Dragging) return;
        Dragging = false;
        if (!Exists) Clear();
    }

    private void Follow()
    {
        var pointed = At(_pointer);
        if (pointed == null) return;
        var target = pointed.Value;
        var order = Order();
        if (Compare(order, target.From, _pressed.From) < 0) Select(_pressed.To, target.From);
        else Select(_pressed.From, Compare(order, target.To, _pressed.To) > 0 ? target.To : _pressed.To);
    }

    private void Select(Caret from, Caret to)
    {
        _carets = new CaretRange(from, to);
        foreach (var view in _marked) view.Selected = null;
        _marked = [];
        if (from == to) return;
        var order = Order();
        var forwards = Compare(order, from, to) < 0;
        var start = forwards ? from : to;
        var end = forwards ? to : from;
        var first = order.IndexOf(start.View);
        var last = order.IndexOf(end.View);
        if (first < 0 || last < 0)
        {
            Clear();
            return;
        }
        _marked = order[first..(last + 1)];
        foreach (var view in _marked) view.Selected = new TextRange(view == start.View ? start.Index : 0, view == end.View ? end.Index : int.MaxValue);
    }

    public void Clear()
    {
        foreach (var view in _marked) view.Selected = null;
        _marked = [];
        _carets = null;
        if (_scope is FollowNewContentPanel panel) panel.HasSelection = false;
        _scope = null;
        Dragging = false;
    }

    public string Text => string.Join(_scope is ScrollPanelBase { Spacing: > 0 } ? "\n\n" : "\n",
        _marked.Where(v => v.Selected != null).Select(v => v.Map.Slice(v.Selected!.Value)).Where(t => t.Length > 0));

    public void Update(int deltaTicks)
    {
        if (_scope == null) return;
        if (IsGone())
        {
            Clear();
            return;
        }
        if (_scope is FollowNewContentPanel following) following.HasSelection = Dragging || Exists;
        if (_scope is ScrollPanelBase panel && Dragging) ScrollWhileOutside(panel, deltaTicks);
        if (Dragging && Exists) Follow();
    }

    private bool IsGone()
    {
        var textChanged = _marked.Any(v => v.Selected == null);
        if (textChanged || !tree.Shown().Contains(_scope!)) return true;
        if (_carets == null) return false;
        var order = Order();
        return !order.Contains(_carets.Value.From.View) || !order.Contains(_carets.Value.To.View);
    }

    private void ScrollWhileOutside(ScrollPanelBase panel, int deltaTicks)
    {
        var outside = RowsOutside(panel.VisibleRect);
        if (outside == 0)
        {
            _scrolled = 0;
            return;
        }
        _scrolled += (double)deltaTicks / TimeSpan.TicksPerSecond * outside * RowsPerSecondAndRowOutside;
        var wholeRows = (int)_scrolled;
        if (wholeRows == 0) return;
        panel.ScrollBy(wholeRows);
        _scrolled -= wholeRows;
    }

    private int RowsOutside(Rect visible)
    {
        var bottom = visible.Y + visible.Height - 1;
        if (_pointer.Y < visible.Y) return _pointer.Y - visible.Y;
        if (_pointer.Y > bottom) return _pointer.Y - bottom;
        if (!Exists) return 0;
        if (_pointer.Y == 0) return -1;
        return _pointer.Y == tree.ScreenHeight - 1 ? 1 : 0;
    }

    public bool OnKey(ConsoleKeyInfo key)
    {
        if (_carets == null) return false;
        var carets = _carets.Value;
        var control = key.Modifiers.HasFlag(ConsoleModifiers.Control);
        var order = Order();
        var at = order.IndexOf(carets.To.View);
        if (at < 0) return false;
        var view = carets.To.View;
        var index = carets.To.Index;
        var map = view.Map;
        switch (key.Key)
        {
            case ConsoleKey.LeftArrow when index > 0: index = control ? Words.PreviousStart(map.Text, index) : map.Previous(index); break;
            case ConsoleKey.RightArrow when index < map.Text.Length: index = control ? Words.NextStart(map.Text, index) : map.Next(index); break;
            case ConsoleKey.LeftArrow:
                if (at == 0) break;
                view = order[at - 1];
                index = view.Map.Text.Length;
                break;
            case ConsoleKey.RightArrow:
                if (at + 1 == order.Count) break;
                view = order[at + 1];
                index = 0;
                break;
            case ConsoleKey.UpArrow or ConsoleKey.DownArrow:
                var direction = key.Key == ConsoleKey.UpArrow ? -1 : 1;
                var column = map[index].Column;
                var row = map[index].Row + direction;
                var last = map[map.Text.Length].Row;
                if (row >= 0 && row <= last) index = map.IndexInRow(column, row);
                else if (at + direction >= 0 && at + direction < order.Count)
                {
                    view = order[at + direction];
                    index = view.Map.IndexInRow(column, direction < 0 ? view.Map[view.Map.Text.Length].Row : 0);
                }
                else index = direction < 0 ? 0 : map.Text.Length;
                break;
            case ConsoleKey.Home: index = map.IndexAt(0, map[index].Row, out _); break;
            case ConsoleKey.End: index = Words.LineAt(map.Text, index).End; break;
            default: return false;
        }
        Dragging = false;
        Select(carets.From, new Caret(view, index));
        (_scope as ScrollPanelBase)?.ScrollTo(view, view.Map[index].Row);
        return true;
    }

    private List<LineView> Order()
    {
        var views = new List<LineView>();
        _scope?.Visit(c =>
        {
            if (c is LineView view) views.Add(view);
        });
        return views;
    }

    private static int Compare(List<LineView> order, Caret a, Caret b) => a.View == b.View ? a.Index.CompareTo(b.Index) : order.IndexOf(a.View).CompareTo(order.IndexOf(b.View));

    private CaretRange? At(Point pointer)
    {
        if (_scope is not { IsShown: true }) return null;
        var visible = _scope.VisibleRect;
        var y = Math.Clamp(pointer.Y, visible.Y, visible.Y + visible.Height - 1);
        var views = Order().FindAll(v => v.IsShown);
        if (views.Count == 0) return null;

        var view = views.Find(v => y < v.VisibleRect.Y + v.VisibleRect.Height);
        if (view == null) return Between(new Caret(views[^1], views[^1].Map.Text.Length));
        if (y < view.VisibleRect.Y) return Between(new Caret(view, 0));
        var index = view.Map.IndexAt(pointer.X - view.ActualRect.X, y - view.ActualRect.Y, out var onText);
        var unit = view.Map.SelectedByClicks(index, onText, _clicks);
        return new CaretRange(new Caret(view, unit.Start), new Caret(view, unit.End));
    }

    private static CaretRange Between(Caret caret) => new(caret, caret);
}
