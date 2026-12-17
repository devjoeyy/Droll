using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class Popup(TuiComponent anchor, string style = "") : PopupBase(style)
{
    public TuiComponent Anchor => anchor;
    public bool Above { get; set; }
    public override bool Modal => false;

    protected internal override Rect AreaIn(Rect screen)
    {
        var position = anchor.ActualRect;
        var width = AutoWidth ? ContentWidthIn(screen) : position.Width;
        var height = ContentHeightIn(screen, width);

        var roomAbove = position.Y - screen.Y;
        var roomBelow = screen.Y + screen.Height - position.Y - position.Height;
        var above = Above ? height <= roomAbove || roomAbove >= roomBelow : height > roomBelow && roomAbove > roomBelow;
        height = Math.Min(height, above ? roomAbove : roomBelow);
        var lastFittingX = screen.X + screen.Width - width;
        var x = Math.Max(screen.X, Math.Min(position.X, lastFittingX));
        return new Rect(x, above ? position.Y - height : position.Y + position.Height, width, height);
    }

    protected internal override bool ClosesWithClickAt(int x, int y)
    {
        var onPopup = VisibleRect.Contains(x, y);
        var onAnchor = anchor.VisibleRect.Contains(x, y);
        return !onPopup && !onAnchor;
    }
}
