namespace Lantern.Tui.Styling;

public class Padding
{
    public Padding(int padding)
    {
        Left = padding;
        Right = padding;
        Top = padding;
        Bottom = padding;
    }

    public Padding(int px, int py)
    {
        Left = px;
        Right = px;
        Top = py;
        Bottom = py;
    }
    public Padding(int left, int right, int top, int bottom)
    {
        Left = left;
        Right = right;
        Top = top;
        Bottom = bottom;
    }

    public Padding Px(int px)
    {
        Left = px;
        Right = px;
        return this;
    }

    public Padding Py(int py)
    {
        Top = py;
        Bottom = py;
        return this;
    }


    public int Left { get; set; }
    public int Right { get; set; }
    public int Top { get; set; }
    public int Bottom { get; set; }
}
