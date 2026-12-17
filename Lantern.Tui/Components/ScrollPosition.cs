namespace Lantern.Tui.Components;

internal class ScrollPosition
{
    private int _visibleLength;

    public int Offset { get; private set; }
    public int OffsetAtEnd { get; private set; }
    public bool CanScroll => OffsetAtEnd > 0;

    public virtual void ScrollBy(int distance) => Offset = Math.Clamp(Offset + distance, 0, OffsetAtEnd);
    public void ScrollToEnd() => Offset = OffsetAtEnd;

    public void Resize(int contentLength, int visibleLength)
    {
        _visibleLength = visibleLength;
        OffsetAtEnd = Math.Max(0, contentLength - visibleLength);
        Offset = Math.Min(Offset, OffsetAtEnd);
    }

    public void Show(int start, int length)
    {
        var end = start + length;
        Offset = Math.Max(Offset, end - _visibleLength);
        Offset = Math.Min(Offset, start);
    }
}
