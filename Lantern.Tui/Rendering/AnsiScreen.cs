using Lantern.Tui.Platform;
using System.Text;

namespace Lantern.Tui.Rendering;

public class AnsiScreen(TextWriter? customOutput = null) : IScreen
{
    private TextWriter _output = TextWriter.Null;
    private Encoding? _previousEncoding;
    private uint? _previousConsoleMode;

    private ScreenBuffer _frame = new(0, 0);
    private ScreenBuffer? _shown;
    private string _shownCursor = "";

    public void BeginSession(string title)
    {
        if (customOutput != null) _output = customOutput;
        else
        {
            _previousEncoding = Console.OutputEncoding;
            Console.OutputEncoding = Encoding.UTF8;
            _previousConsoleMode = WindowsConsole.EnableAnsi();
            _output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { AutoFlush = false };
        }
        _shown = null;
        Send(Ansi.EnterAltScreen + Ansi.SetTitle(title) + Ansi.AutowrapOff + Ansi.HideCursor + Ansi.CursorBlinkingBar);
    }

    public void EndSession()
    {
        Send(Ansi.Normal + Ansi.CursorDefaultShape + Ansi.ShowCursor + Ansi.AutowrapOn + Ansi.ExitAltScreen);
        if (_previousConsoleMode != null) WindowsConsole.RestoreOutput(_previousConsoleMode.Value);
        if (_previousEncoding != null) Console.OutputEncoding = _previousEncoding;
        _previousConsoleMode = null;
        _previousEncoding = null;
    }

    public ScreenBuffer BeginFrame(int width, int height)
    {
        if (width == _frame.Width && height == _frame.Height) _frame.Clear();
        else
        {
            _frame = new ScreenBuffer(width, height);
            _shown = null;
        }
        return _frame;
    }

    public void EndFrame()
    {
        var difference = (_shown == null ? Ansi.Normal + Ansi.ClearScreen : "") + _frame.Difference(_shown);
        var cursor = _frame.Cursor != null ? Ansi.MoveTo(_frame.Cursor.Value.X, _frame.Cursor.Value.Y) + Ansi.ShowCursor : Ansi.HideCursor;
        var nothingChanged = difference.Length == 0 && cursor == _shownCursor;
        if (nothingChanged) return;
        _shownCursor = cursor;
        var previous = _shown;
        _shown = _frame;
        _frame = previous ?? new ScreenBuffer(_frame.Width, _frame.Height);
        Send(Ansi.BeginSynchronizedUpdate + Ansi.HideCursor + difference + cursor + Ansi.EndSynchronizedUpdate);
    }

    private void Send(string text)
    {
        _output.Write(text);
        _output.Flush();
    }
}
