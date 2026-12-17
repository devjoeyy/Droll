using System.Text;
using System.Text.RegularExpressions;

namespace Lantern.Tui.Tests;

public partial class Terminal(TuiComponent root, int width = 40, int height = 10)
{
    public record struct Cell(string Text, string Style);

    private readonly StringWriter _output = new();
    private readonly VisualTree _tree = new() { Root = root };
    private AnsiScreen? _screen;
    private Cell[,] _cells = new Cell[width, height];
    private string _style = "";
    private (int X, int Y) _position;

    public int Sent { get; private set; }
    public bool CursorVisible { get; private set; }
    public (int X, int Y) Cursor { get; private set; }
    public VisualTree Tree => _tree;

    public Terminal Focus(TuiComponent? component = null)
    {
        if (component == null) _tree.FocusFirst();
        else Assert.True(_tree.Focus(component));
        return this;
    }

    public Terminal Draw(int deltaTicks = 1)
    {
        if (_screen == null) (_screen = new AnsiScreen(_output)).BeginSession("test");
        _tree.Update(deltaTicks);
        _tree.Layout(width, height);
        _tree.Draw(deltaTicks, _screen.BeginFrame(width, height));
        _screen.EndFrame();
        var sent = _output.ToString();
        _output.GetStringBuilder().Clear();
        Sent = sent.Length;
        Receive(sent);
        return this;
    }

    public string Row(int y) => string.Concat(Enumerable.Range(0, width).Select(x => _cells[x, y].Text)).TrimEnd();
    public string Text => string.Join('\n', Enumerable.Range(0, height).Select(Row)).TrimEnd();
    public Cell this[int x, int y] => _cells[x, y];
    public Cell[,] Cells => (Cell[,])_cells.Clone();

    public MouseEvent Mouse(MouseAction action, int x, int y, int wheel = 0, MouseButton button = MouseButton.Left)
    {
        var e = new MouseEvent { Action = action, Button = action == MouseAction.Wheel ? MouseButton.None : button, ScreenX = x, ScreenY = y, Wheel = wheel };
        _tree.Handle(e);
        Draw();
        return e;
    }

    public MouseEvent Click(int x, int y)
    {
        var e = Mouse(MouseAction.Press, x, y);
        Mouse(MouseAction.Release, x, y);
        return e;
    }

    public void Drag(int x, int y, int toX, int toY)
    {
        Mouse(MouseAction.Press, x, y);
        Mouse(MouseAction.Drag, toX, toY);
        Mouse(MouseAction.Release, toX, toY);
    }

    public KeyEvent Press(ConsoleKey key, char character = '\0', bool shift = false, bool control = false, bool pasted = false)
    {
        var e = new KeyEvent(new ConsoleKeyInfo(character, key, shift, false, control)) { Pasted = pasted };
        _tree.Handle(e);
        Draw();
        return e;
    }

    public string WithBackground(Color color)
    {
        var style = $"48;2;{color.R};{color.G};{color.B}";
        return string.Join('\n', Enumerable.Range(0, height).Select(y => string.Concat(Enumerable.Range(0, width).Where(x => _cells[x, y].Style.Contains(style)).Select(x => _cells[x, y].Text))).Where(r => r.Length > 0));
    }

    [GeneratedRegex(@"\x1b\[([?\d; ]*)([A-Za-z])|\x1b\].*?(\x07|\x1b\\)", RegexOptions.Singleline)]
    private static partial Regex Sequence { get; }

    private void Receive(string text)
    {
        var at = 0;
        while (at < text.Length)
        {
            var match = Sequence.Match(text, at);
            if (match.Success && match.Index == at)
            {
                at += match.Length;
                Run(match.Groups[2].Value, match.Groups[1].Value);
                continue;
            }
            var rune = Rune.GetRuneAt(text, at);
            at += rune.Utf16SequenceLength;
            Assert.False(Rune.IsControl(rune), $"control character {rune.Value:x}");
            var cells = Formatting.Cells.Of(rune);
            Assert.True(_position.X + cells <= width, "written outside of the screen");
            _cells[_position.X, _position.Y] = new Cell(rune.ToString(), _style);
            if (cells == 2) _cells[_position.X + 1, _position.Y] = new Cell("", _style);
            _position.X += cells;
        }
    }

    private void Run(string command, string arguments)
    {
        if (command == "H")
        {
            var parts = arguments.Split(';');
            _position = (int.Parse(parts[1]) - 1, int.Parse(parts[0]) - 1);
            Cursor = _position;
        }
        else if (command == "J") for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) _cells[x, y] = new Cell(" ", "");
        else if (command == "m") _style = arguments is "0" or "" ? "" : arguments.StartsWith("0;") ? arguments : Merge(_style, arguments);
        else if (arguments == "?25") CursorVisible = command == "h";
    }

    private static string Merge(string style, string change)
    {
        var kind = change[..Math.Min(3, change.Length)];
        return string.Join(' ', style.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(s => kind is not ("38;" or "48;") || !s.StartsWith(kind)).Append(change).Order());
    }
}
