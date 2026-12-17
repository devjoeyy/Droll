namespace Lantern.Tui.Tests;

public class Placing(TuiComponent child, Action<TuiComponent> place) : TuiComponent
{
    public override List<TuiComponent> VisibleChildren => [child];
    protected override void LayoutChildren(Rect area) => place(child);
}
