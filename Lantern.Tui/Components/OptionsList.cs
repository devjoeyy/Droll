using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class OptionsList : ListView
{
    public class Option(string text, object? value)
    {
        public string Text { get; set; } = text;
        public object? Value { get; set; } = value;
        public Ty As<Ty>(Ty defaultValue) => Value is Ty typed ? typed : defaultValue;

        public static Option Create(string text) => new(text, text);
        public static Option Create(string text, object? value) => new(text, value);
        public static implicit operator Option(string text) => Create(text);
    }

    private readonly record struct Row(int Option, string Text);
    private List<Row> _rows = [];

    public OptionsList() { }
    public OptionsList(string id, string style = "") : base(id, style) { }

    public List<Option> Options { get; set; } = [];
    public int SelectedIndex { get => SelectedItem; set => Select(Math.Clamp(value, NothingSelected, Options.Count - 1)); }
    public Option? SelectedOption => HasSelectedItem ? Options[SelectedItem] : null;
    public Action<Option>? OnSubmitted { get; set; }
    public Action<Option?>? OnSelectionChanged { get; set; }

    protected override int ItemCount => Options.Count;
    protected override int FirstRowOf(int item) => item < Options.Count ? _rows.FindIndex(r => r.Option == item) : _rows.Count;
    protected override int ItemAt(int row) => _rows[row].Option;
    protected override void OnItemSelected() => OnSelectionChanged?.Invoke(SelectedOption);

    protected override bool Enter(int item)
    {
        if (SelectedOption == null) return false;
        OnSubmitted?.Invoke(SelectedOption);
        return true;
    }

    public override int MeasureWidth(int available) => Options.Select(o => Cells.WidestLine(o.Text)).DefaultIfEmpty(0).Max();
    public override int MeasureHeight(int width) => Math.Max(1, RowsFor(width).Count);

    private List<Row> RowsFor(int width)
    {
        var rows = new List<Row>();
        for (var i = 0; i < Options.Count; i++)
            foreach (var text in TextLayout.Wrap(Options[i].Text, Math.Max(1, width))) rows.Add(new Row(i, text));
        return rows;
    }

    protected override void LayoutChildren(Rect area)
    {
        _rows = RowsFor(area.Width);
        base.LayoutChildren(area);
    }

    protected override void DrawItem(IDrawSurface surface, int y, int item, int rowInItem, TextStyle style) =>
        surface.DrawText(0, y, _rows[FirstRowOf(item) + rowInItem].Text, style);
}
