using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class Table<T>(string id, string style, Func<IReadOnlyList<T>> source, Func<T, object> key, params Column<T>[] columns) : ListView(id, style) where T : class
{
    private const int Margin = 1;
    private const int GapBetweenColumns = 2;
    private IReadOnlyList<T> _items = [];
    private object? _selectedKey;
    private int[] _widths = [];

    public string Empty { get; set; } = "";
    public Action<T>? OnEnter { get; set; }
    public Func<ConsoleKeyInfo, T, bool>? OnKey { get; set; }
    public T? Selected => HasSelectedItem ? _items[SelectedItem] : null;

    protected override int ItemCount => _items.Count;
    protected virtual bool HasHeader => true;
    protected override int HeaderRows => HasHeader ? 1 : 0;

    public void SelectKey(object itemKey) => _selectedKey = itemKey;
    protected override void OnItemSelected() => _selectedKey = key(_items[SelectedItem]);

    protected override bool Enter(int item)
    {
        OnEnter?.Invoke(_items[item]);
        return OnEnter != null;
    }

    protected override bool UseKey(ConsoleKeyInfo pressed, int item) => OnKey != null && OnKey(pressed, _items[item]);

    public override void Update(int deltaTicks)
    {
        _items = source();
        if (_items.Count == 0) return;
        var item = IndexOf(_selectedKey) ?? Math.Clamp(SelectedItem, 0, _items.Count - 1);
        if (item != SelectedItem) Select(item);
        _selectedKey = key(_items[item]);
    }

    private int? IndexOf(object? itemKey)
    {
        for (var i = 0; i < _items.Count; i++) if (key(_items[i]).Equals(itemKey)) return i;
        return null;
    }

    public override int MeasureWidth(int available)
    {
        var items = source();
        if (items.Count == 0) return Cells.Of(Empty) + 2 * Margin;
        return columns.Sum(c => c.Width > 0 ? c.Width : WidestIn(c, items)) + SpaceAroundColumns;
    }

    public override int MeasureHeight(int width) => HeaderRows + Math.Max(1, source().Count);

    private int SpaceAroundColumns => 2 * Margin + (columns.Length - 1) * GapBetweenColumns;
    private int WidestIn(Column<T> column, IReadOnlyList<T> items) => items.Select(column.Text).Append(HasHeader ? column.Header : "").Max(Cells.Of);

    protected override void LayoutChildren(Rect area)
    {
        base.LayoutChildren(area);
        _widths = [.. columns.Select(c => c.Width == Column<T>.Fit ? Math.Min(area.Width / 2, WidestIn(c, _items)) : c.Width)];
        var free = Math.Max(4, area.Width - _widths.Sum() - SpaceAroundColumns);
        for (var i = 0; i < _widths.Length; i++) if (_widths[i] == 0) _widths[i] = free;
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        if (_items.Count == 0)
        {
            DrawEmpty(surface);
            return;
        }
        if (HasHeader) DrawCells(surface, 0, c => c.Header, _ => null, surface.StyleOf("header"));
        base.Draw(deltaTicks, surface);
    }

    private void DrawEmpty(IDrawSurface surface)
    {
        var lines = TextLayout.Wrap(Empty, surface.Width - 2 * Margin);
        for (var i = 0; i < lines.Count; i++) surface.DrawText(Margin, HeaderRows + i, lines[i], "empty");
    }

    protected override void DrawItem(IDrawSurface surface, int y, int item, int rowInItem, TextStyle style) =>
        DrawCells(surface, y, c => c.Text(_items[item]), c => c.Specifier?.Invoke(_items[item]), style);

    private void DrawCells(IDrawSurface surface, int y, Func<Column<T>, string> text, Func<Column<T>, string?> specifier, TextStyle style)
    {
        var x = Margin;
        for (var i = 0; i < columns.Length; i++)
        {
            var shown = Cells.Clip(text(columns[i]), _widths[i]);
            var indent = columns[i].Right ? _widths[i] - Cells.Of(shown) : 0;
            surface.DrawText(x + indent, y, shown, surface.StyleOf(specifier(columns[i])).Or(style));
            x += _widths[i] + GapBetweenColumns;
        }
    }
}
