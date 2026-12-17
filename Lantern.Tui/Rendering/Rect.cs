using Lantern.Tui.Styling;

namespace Lantern.Tui.Rendering;

public readonly record struct Rect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;

    public Rect Intersect(Rect other)
    {
        var x = Math.Max(X, other.X);
        var y = Math.Max(Y, other.Y);
        var right = Math.Min(X + Width, other.X + other.Width);
        var bottom = Math.Min(Y + Height, other.Y + other.Height);
        return new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }

    public Rect Shrink(Padding padding)
    {
        var left = Width * padding.Left / 100;
        var right = Width * padding.Right / 100;
        var top = Height * padding.Top / 100;
        var bottom = Height * padding.Bottom / 100;
        return new Rect(X + left, Y + top, Math.Max(0, Width - left - right), Math.Max(0, Height - top - bottom));
    }

    public Rect Align(int width, int height, HorizontalAlignment horizontal = HorizontalAlignment.Left, VerticalAlignment vertical = VerticalAlignment.Top)
    {
        var x = horizontal switch
        {
            HorizontalAlignment.Center => X + (Width - width) / 2,
            HorizontalAlignment.Right => X + Width - width,
            _ => X
        };
        var y = vertical switch
        {
            VerticalAlignment.Center => Y + (Height - height) / 2,
            VerticalAlignment.Bottom => Y + Height - height,
            _ => Y
        };
        return new Rect(x, y, width, height);
    }
}
