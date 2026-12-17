using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class StackPanel : TuiComponent
{
    public StackPanel() { }
    public StackPanel(string id, string style = "") : base(id, style) { }

    public Orientation Orientation { get; set; } = Orientation.Vertical;
    public override List<TuiComponent> VisibleChildren { get; } = [];

    public override int MeasureWidth(int available) =>
        Orientation == Orientation.Vertical ? base.MeasureWidth(available) : VisibleChildren.Sum(c => c.MeasureWidth(available));

    public override int MeasureHeight(int width)
    {
        var area = new Rect(0, 0, width, 0);
        if (Orientation == Orientation.Vertical) return VisibleChildren.Sum(c => c.MeasureHeight(c.WidthIn(area)));
        var widths = ColumnWidths(area);
        return VisibleChildren.Select((c, i) => c.MeasureHeight(widths[i])).DefaultIfEmpty(1).Max();
    }

    protected override void LayoutChildren(Rect area)
    {
        if (Orientation == Orientation.Vertical) LayoutRows(area);
        else LayoutColumns(area);
    }

    private void LayoutRows(Rect area)
    {
        var horizontal = Style.Get("", "halign-content", HorizontalAlignment.Left);
        var vertical = Style.Get("", "valign-content", VerticalAlignment.Top);
        var widths = VisibleChildren.ConvertAll(c => c.WidthIn(area));
        var content = VisibleChildren.Select((c, i) => c.AutoHeight ? c.MeasureHeight(widths[i]) : 0).ToList();
        var shares = Share(Math.Max(0, area.Height - content.Sum()), VisibleChildren.Select(c => c.AutoHeight ? 0 : c.PHeight));

        var y = area.Align(area.Width, Math.Min(area.Height, content.Sum() + shares.Sum()), vertical: vertical).Y;
        for (var i = 0; i < VisibleChildren.Count; i++)
        {
            var row = area with { Y = y, Height = content[i] + shares[i] };
            VisibleChildren[i].Layout(row.Align(widths[i], row.Height, horizontal));
            y += row.Height;
        }
    }

    private void LayoutColumns(Rect area)
    {
        var horizontal = Style.Get("", "halign-content", HorizontalAlignment.Left);
        var vertical = Style.Get("", "valign-content", VerticalAlignment.Top);
        var widths = ColumnWidths(area);

        var x = area.Align(Math.Min(area.Width, widths.Sum()), area.Height, horizontal).X;
        for (var i = 0; i < VisibleChildren.Count; i++)
        {
            var column = area with { X = x, Width = widths[i] };
            VisibleChildren[i].Layout(column.Align(column.Width, VisibleChildren[i].HeightIn(column), vertical: vertical));
            x += column.Width;
        }
    }

    private List<int> ColumnWidths(Rect area)
    {
        var content = VisibleChildren.ConvertAll(c => c.AutoWidth ? c.WidthIn(area) : 0);
        var shares = Share(Math.Max(0, area.Width - content.Sum()), VisibleChildren.Select(c => c.AutoWidth ? 0 : c.PWidth));
        return [.. content.Zip(shares, (a, b) => a + b)];
    }

    private static List<int> Share(int length, IEnumerable<int> percentages)
    {
        var parts = percentages.Select(p => Math.Max(0, p)).ToList();
        var scale = Math.Max(100, parts.Sum());
        var shares = new List<int>();
        var before = 0;
        foreach (var part in parts)
        {
            shares.Add(length * (before + part) / scale - length * before / scale);
            before += part;
        }
        return shares;
    }
}
