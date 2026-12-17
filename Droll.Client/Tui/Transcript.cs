namespace Droll.Client.Tui;

public class Transcript : FollowNewContentPanel
{
    private bool _expanded;

    public Transcript() : base("transcript", Theme.ScrollBar)
    {
        Spacing = 1;
        MouseOnly = true;
    }

    public bool IsEmpty => VisibleChildren.Count == 0;

    public bool Expanded
    {
        get => _expanded;
        set
        {
            _expanded = value;
            foreach (var block in VisibleChildren.OfType<Block>()) block.Expanded = value;
        }
    }

    public T Add<T>(T block) where T : TuiComponent
    {
        if (block is Block b) (b.Expanded, b.OnClicked) = (_expanded, StayHere);
        VisibleChildren.Add(block);
        return block;
    }

    public void Clear()
    {
        VisibleChildren.Clear();
        ScrollToEnd();
    }

    protected override int SpacingBetween(TuiComponent previous, TuiComponent next, int width) =>
        IsShortCall(previous, width) && IsShortCall(next, width) ? 0 : Spacing;

    private static bool IsShortCall(TuiComponent block, int width) => block is ToolBlock && block.MeasureHeight(width) == 1;
}
