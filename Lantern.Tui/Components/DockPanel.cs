using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class DockPanel : TuiComponent
{
    public DockPanel() { }
    public DockPanel(string id, string style = "") : base(id, style) { }

    public TuiComponent? Top { get; set; }
    public TuiComponent? Bottom { get; set; }
    public TuiComponent? Left { get; set; }
    public TuiComponent? Right { get; set; }
    public TuiComponent? Fill { get; set; }
    public override List<TuiComponent> VisibleChildren => [.. new[] { Top, Left, Fill, Right, Bottom }.OfType<TuiComponent>()];

    public override int MeasureWidth(int available)
    {
        var middle = (Left?.MeasureWidth(available) ?? 0) + (Fill?.MeasureWidth(available) ?? 0) + (Right?.MeasureWidth(available) ?? 0);
        return Math.Max(middle, Math.Max(Top?.MeasureWidth(available) ?? 0, Bottom?.MeasureWidth(available) ?? 0));
    }

    public override int MeasureHeight(int width)
    {
        var left = Left?.WidthIn(new Rect(0, 0, width, 0)) ?? 0;
        var right = Right?.WidthIn(new Rect(0, 0, width, 0)) ?? 0;
        var middle = Math.Max(Fill?.MeasureHeight(width - left - right) ?? 0, Math.Max(Left?.MeasureHeight(left) ?? 0, Right?.MeasureHeight(right) ?? 0));
        return (Top?.MeasureHeight(width) ?? 0) + middle + (Bottom?.MeasureHeight(width) ?? 0);
    }

    protected override void LayoutChildren(Rect area)
    {
        var rest = area;
        if (Top != null)
        {
            var height = Math.Min(rest.Height, Top.HeightIn(area));
            Top.Layout(rest with { Height = height });
            rest = rest with { Y = rest.Y + height, Height = rest.Height - height };
        }
        if (Bottom != null)
        {
            var height = Math.Min(rest.Height, Bottom.HeightIn(area));
            Bottom.Layout(rest with { Y = rest.Y + rest.Height - height, Height = height });
            rest = rest with { Height = rest.Height - height };
        }
        if (Left != null)
        {
            var width = Math.Min(rest.Width, Left.WidthIn(area));
            Left.Layout(rest with { Width = width });
            rest = rest with { X = rest.X + width, Width = rest.Width - width };
        }
        if (Right != null)
        {
            var width = Math.Min(rest.Width, Right.WidthIn(area));
            Right.Layout(rest with { X = rest.X + rest.Width - width, Width = width });
            rest = rest with { Width = rest.Width - width };
        }
        Fill?.Layout(rest);
    }
}
