using Lantern.Tui.Eventing;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public abstract class ListView : TuiComponent
{
    private readonly FollowingScrollPosition _scroll = new();

    protected ListView() { }
    protected ListView(string id, string style) : base(id, style) { }

    public override bool CanFocus => true;
    public override string StateSpecifier => States(Focused, hovered: false);

    protected abstract int ItemCount { get; }
    protected const int NothingSelected = -1;
    protected int SelectedItem { get; private set; } = NothingSelected;
    protected bool HasSelectedItem => SelectedItem >= 0 && SelectedItem < ItemCount;

    protected virtual int HeaderRows => 0;
    protected virtual int FooterRows => 0;

    protected virtual int FirstRowOf(int item) => item;
    protected virtual int ItemAt(int row) => row;

    protected abstract void DrawItem(IDrawSurface surface, int y, int item, int rowInItem, TextStyle style);
    protected abstract bool Enter(int item);
    protected virtual bool UseKey(ConsoleKeyInfo key, int item) => false;
    protected virtual void OnItemSelected() { }
    protected virtual int ItemNextTo(int item, int direction) => Math.Clamp(item + direction, 0, ItemCount - 1);
    protected virtual void OnItemClicked(int item, int clicks)
    {
        if (clicks == 2) Enter(item);
    }

    private int RowCount => FirstRowOf(ItemCount);
    private int VisibleRows => Math.Max(1, ActualRect.Height - HeaderRows - FooterRows);

    protected void Select(int item)
    {
        _scroll.FollowAgain();
        if (item == SelectedItem) return;
        SelectedItem = item;
        OnItemSelected();
    }

    private void SelectNearest(int item) => Select(Math.Clamp(item, 0, ItemCount - 1));

    private void Step(int direction) => Select(SelectedItem == NothingSelected ? 0 : ItemNextTo(SelectedItem, direction));

    public override void OnFocusedKeyPressed(KeyEvent keyEvent)
    {
        if (ItemCount > 0) keyEvent.Handled = TryMove(keyEvent.Key.Key) || TryUse(keyEvent.Key);
    }

    private bool TryMove(ConsoleKey key)
    {
        switch (key)
        {
            case ConsoleKey.UpArrow: Step(-1); return true;
            case ConsoleKey.DownArrow: Step(1); return true;
            case ConsoleKey.PageUp: SelectNearest(SelectedItem - VisibleRows); return true;
            case ConsoleKey.PageDown: SelectNearest(SelectedItem + VisibleRows); return true;
            case ConsoleKey.Home: SelectNearest(0); return true;
            case ConsoleKey.End: SelectNearest(ItemCount - 1); return true;
            default: return false;
        }
    }

    private bool TryUse(ConsoleKeyInfo key)
    {
        if (!HasSelectedItem) return false;
        return (key.Key == ConsoleKey.Enter && Enter(SelectedItem)) || UseKey(key, SelectedItem);
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        if (mouseEvent.Action == MouseAction.Wheel) Scroll(mouseEvent);
        else if (mouseEvent.IsClick) Click(mouseEvent);
    }

    private void Scroll(MouseEvent wheel)
    {
        if (!_scroll.CanScroll) return;
        _scroll.ScrollBy(wheel.Wheel);
        wheel.Handled = true;
    }

    private void Click(MouseEvent click)
    {
        var item = ItemAtPointer(click.Y);
        if (item == null) return;
        Select(item.Value);
        OnItemClicked(item.Value, click.Clicks);
        click.Handled = true;
    }

    protected int? ItemAtPointer(int y)
    {
        var row = y - HeaderRows;
        var isOnItem = row >= 0 && row < VisibleRows && _scroll.Offset + row < RowCount;
        return isOnItem ? ItemAt(_scroll.Offset + row) : null;
    }

    protected override void LayoutChildren(Rect area)
    {
        _scroll.Resize(RowCount, VisibleRows);
        if (!HasSelectedItem) return;
        var firstRow = FirstRowOf(SelectedItem);
        _scroll.Follow(firstRow, FirstRowOf(SelectedItem + 1) - firstRow);
    }

    protected int PositionOf(int item) => HeaderRows + FirstRowOf(item) - _scroll.Offset;

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var hovered = Pointer != null && Enabled ? ItemAtPointer(Pointer.Value.Y) : null;
        var end = Math.Min(RowCount, _scroll.Offset + VisibleRows);
        for (var row = _scroll.Offset; row < end; row++)
        {
            var item = ItemAt(row);
            var y = HeaderRows + row - _scroll.Offset;
            var style = Style.GetText(StateOf(item, hovered: item == hovered));
            if (style.Background != null) surface.Fill(0, y, surface.Width, 1, style.Background.Value);
            DrawItem(surface, y, item, row - FirstRowOf(item), style with { Background = null });
        }
    }

    protected virtual string SelectedState => Focused ? "selected" : "inactive selected";

    private string StateOf(int item, bool hovered)
    {
        var selected = item == SelectedItem && Enabled ? SelectedState : "";
        if (!hovered) return selected;
        return selected.Length > 0 ? $"{selected} hover" : "hover";
    }
}
