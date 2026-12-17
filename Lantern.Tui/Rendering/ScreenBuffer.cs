using Lantern.Tui.Styling;
using System.Text;

namespace Lantern.Tui.Rendering;

public class ScreenBuffer(int width, int height)
{
    public readonly record struct Cell(int Rune, Color Foreground, Color Background, TextWeight Weight)
    {
        public static readonly Cell Blank = new(' ', Color.From(0xFFFFFF), Color.From(0), TextWeight.Normal);
        public bool IsRightHalf => Rune == 0;
    }

    private readonly Cell[] _cells = NewCells(width * height);

    public int Width => width;
    public int Height => height;
    public Point? Cursor { get; set; }
    public Cell this[int x, int y] => _cells[y * width + x];

    private static Cell[] NewCells(int count)
    {
        var cells = new Cell[count];
        Array.Fill(cells, Cell.Blank);
        return cells;
    }

    public void Clear()
    {
        Array.Fill(_cells, Cell.Blank);
        Cursor = null;
    }

    public void Set(int x, int y, Rune rune, int cells, Color foreground, Color? background, TextWeight weight)
    {
        RemoveHalfCharactersAround(x, y);
        if (cells == 2) RemoveHalfCharactersAround(x + 1, y);
        var i = y * width + x;
        _cells[i] = new Cell(rune.Value, foreground, background ?? _cells[i].Background, weight);
        if (cells == 2) _cells[i + 1] = _cells[i] with { Rune = 0 };
    }

    public void Restyle(int x, int y, TextStyle style)
    {
        ref var cell = ref _cells[y * width + x];
        cell = cell with { Foreground = style.Foreground ?? cell.Foreground, Background = style.Background ?? cell.Background, Weight = style.Weight ?? cell.Weight };
    }

    private void RemoveHalfCharactersAround(int x, int y)
    {
        var i = y * width + x;
        if (_cells[i].IsRightHalf && x > 0) _cells[i - 1] = _cells[i - 1] with { Rune = ' ' };
        if (x + 1 < width && _cells[i + 1].IsRightHalf) _cells[i + 1] = _cells[i + 1] with { Rune = ' ' };
        if (_cells[i].IsRightHalf) _cells[i] = _cells[i] with { Rune = ' ' };
    }

    public string Difference(ScreenBuffer? shown)
    {
        var output = new StringBuilder();
        var (cursorX, cursorY) = (-1, -1);
        Cell? style = null;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var cell = _cells[y * width + x];
                if (cell.IsRightHalf || (shown != null && cell == shown[x, y])) continue;
                if (cursorX != x || cursorY != y) output.Append(Ansi.MoveTo(x, y));
                WriteStyle(output, cell, style);
                style = cell;
                output.Append(new Rune(cell.Rune).ToString());
                var wide = x + 1 < width && _cells[y * width + x + 1].IsRightHalf;
                (cursorX, cursorY) = wide ? (-1, -1) : (x + 1, y);
            }
        }
        return output.ToString();
    }

    private static void WriteStyle(StringBuilder output, Cell cell, Cell? before)
    {
        var all = before == null || before.Value.Weight != cell.Weight;
        if (all) output.Append(Ansi.SetWeight(cell.Weight));
        if (all || before!.Value.Foreground != cell.Foreground) output.Append(Ansi.Fg(cell.Foreground));
        if (all || before!.Value.Background != cell.Background) output.Append(Ansi.Bg(cell.Background));
    }
}
