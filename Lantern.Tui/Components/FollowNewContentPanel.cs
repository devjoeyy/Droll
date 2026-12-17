using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class FollowNewContentPanel : ScrollPanelBase
{
    private bool _staysHere;

    public FollowNewContentPanel() { }
    public FollowNewContentPanel(string id, string style = "") : base(id, style) { }

    internal bool HasSelection { get; set; }
    public void StayHere() => _staysHere = true;

    protected override void LayoutChildren(Rect area)
    {
        var wasAtEnd = RowsBelow == 0;
        var followsNewContent = wasAtEnd && !_staysHere && !HasSelection;
        if (followsNewContent) ScrollToEnd();
        _staysHere = false;
        base.LayoutChildren(area);
    }
}
