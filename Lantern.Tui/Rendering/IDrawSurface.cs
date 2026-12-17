using Lantern.Tui.Styling;

namespace Lantern.Tui.Rendering;

public interface IDrawSurface
{
    int Width { get; }
    int Height { get; }
    TextStyle Style { get; }
    TextStyle StyleOf(string? specifier);

    void SetCursor(int x, int y);
    int DrawText(int x, int y, string text, TextStyle style = default);
    void Fill(int x, int y, int width, int height, Color background);
    void Restyle(int x, int y, int width, TextStyle style);
}
