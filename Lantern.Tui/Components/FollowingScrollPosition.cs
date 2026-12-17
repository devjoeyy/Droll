namespace Lantern.Tui.Components;

internal class FollowingScrollPosition : ScrollPosition
{
    private bool _userScrolledAway;

    public override void ScrollBy(int distance)
    {
        base.ScrollBy(distance);
        _userScrolledAway = true;
    }

    public void FollowAgain() => _userScrolledAway = false;

    public void Follow(int start, int length)
    {
        if (!_userScrolledAway) Show(start, length);
    }
}
