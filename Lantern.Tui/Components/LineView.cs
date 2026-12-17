using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public abstract class LineView : TuiComponent
{
    internal static readonly TextStyle DefaultSelection = new(Color.Parse("#ffffff"), Color.Parse("#2f5c9c"));

    private IReadOnlyList<TextLine>? _lines;
    private IReadOnlyList<TextLine> _latest = [];
    private (int Width, DrawStyle Style) _madeFor;
    private TextMap? _map;
    private TextRange? _selected;

    protected LineView() { }
    protected LineView(string id, string style) : base(id, style) { }

    public int Indent { get; set; }

    protected abstract IEnumerable<TextLine> Render(int width);

    protected void Invalidate() => _lines = null;

    private IReadOnlyList<TextLine> Lines(int width)
    {
        width = Math.Max(1, width - Indent);
        if (_lines != null && _madeFor == (width, Style)) return _lines;
        _madeFor = (width, Style);
        var selectedText = _selected != null ? Map.Slice(_selected.Value) : "";
        _latest = _lines = [.. Render(width)];
        _map = null;
        if (_selected != null && !StillSelects(_selected.Value, selectedText)) _selected = null;
        return _lines;
    }

    private bool StillSelects(TextRange range, string text)
    {
        var everything = range.Start == 0 && range.End == int.MaxValue;
        if (everything) return true;
        var start = Math.Min(range.Start, Map.Text.Length);
        return Map.Text.AsSpan(start).StartsWith(text);
    }

    protected IReadOnlyList<TextLine> Latest => _latest;
    internal TextMap Map => _map ??= new TextMap(_latest, Indent);

    internal TextRange? Selected { get => _selected; set => _selected = value; }

    public override int MeasureWidth(int available) => Indent + Lines(available).Select(l => l.Spans.Sum(s => Cells.Of(s.Text))).DefaultIfEmpty(0).Max();
    public override int MeasureHeight(int width) => Lines(width).Count;

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var lines = Lines(surface.Width);
        for (var y = 0; y < lines.Count; y++) surface.DrawLine(Indent, y, lines[y]);
        if (_selected != null) surface.DrawSelection(Map, _selected.Value, Style.GetText("selection", DefaultSelection));
    }
}
