using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class BorderPanel : TuiComponent
{
    public BorderPanel() { }
    public BorderPanel(string id, string style = "") : base(id, style) { }

    public TuiComponent? Child { get; set; }
    public string Title { get; set; } = "";
    public override string StateSpecifier => States(ChildFocused, Hovered);
    public override List<TuiComponent> VisibleChildren => Child != null ? [Child] : [];

    public override int MeasureWidth(int available) => Math.Max(2 + (Child?.MeasureWidth(Math.Max(0, available - 2)) ?? 0), Border.WidthOfTitle(Title));
    public override int MeasureHeight(int width) => 2 + (Child?.MeasureHeight(Math.Max(0, width - 2)) ?? 0);

    protected override void LayoutChildren(Rect area)
    {
        var inside = new Rect(area.X + 1, area.Y + 1, area.Width - 2, area.Height - 2);
        base.LayoutChildren(inside);
    }

    public override void Draw(int deltaTicks, IDrawSurface surface) => Border.Draw(surface, Style, StateSpecifier, Title);
}
