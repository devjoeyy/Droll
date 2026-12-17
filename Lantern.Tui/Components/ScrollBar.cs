using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

internal class ScrollBar
{
    private int _position;
    private int _highestPosition;
    private int _height;
    private int _thumbLength;
    private int _grabbedThumbRow;

    public bool CanScroll => _highestPosition > 0;
    public bool Dragging { get; private set; }

    private int ThumbRoom => _height - _thumbLength;
    private int ThumbStart => CanScroll ? (int)Math.Round((double)_position / _highestPosition * ThumbRoom) : 0;

    public void Update(int position, int contentHeight, int height)
    {
        _position = position;
        _height = height;
        _highestPosition = Math.Max(0, contentHeight - height);
        _thumbLength = Math.Clamp(height * height / Math.Max(1, contentHeight), 1, Math.Max(1, height));
    }

    public void Grab(int y)
    {
        var thumbRow = y - ThumbStart;
        var isOnThumb = thumbRow >= 0 && thumbRow < _thumbLength;
        var middle = _thumbLength / 2;
        _grabbedThumbRow = isOnThumb ? thumbRow : middle;
        Dragging = true;
    }

    public void Release() => Dragging = false;

    public int PositionAt(int y)
    {
        if (ThumbRoom == 0) return _position;
        var thumbStart = y - _grabbedThumbRow;
        return (int)Math.Round((double)thumbStart / ThumbRoom * _highestPosition);
    }

    public void Draw(IDrawSurface surface, int x, bool hovered)
    {
        var thumb = Dragging || hovered ? "thumb-hover thumb" : "thumb";
        for (var y = 0; y < _height; y++)
        {
            var isThumb = y >= ThumbStart && y < ThumbStart + _thumbLength;
            surface.DrawText(x, y, isThumb ? "┃" : "│", isThumb ? thumb : "bar");
        }
    }
}
