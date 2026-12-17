using Lantern.Tui.Eventing;
using System.Text.RegularExpressions;

namespace Lantern.Tui.Input;

internal partial class TerminalSequences
{
    private const int Longest = 24;
    private readonly List<ConsoleKeyInfo> _pending = [];
    private string _text = "";

    [GeneratedRegex(@"^\x1b(\[(<(\d+(;(\d+(;(\d+)?)?)?)?)?)?)?$")]
    private static partial Regex MouseBeginning { get; }

    [GeneratedRegex(@"^\x1b\[<(\d{1,4});(\d{1,5});(\d{1,5})([Mm])$")]
    private static partial Regex Mouse { get; }

    [GeneratedRegex(@"^\x1b\[\d{1,6}(;\d{0,3})?$")]
    private static partial Regex KeyBeginning { get; }

    [GeneratedRegex(@"^\x1b\[(?<code>\d{1,6})(;(?<modifiers>\d{1,3}))?u$")]
    private static partial Regex Key { get; }

    public IEnumerable<EventBase> Add(ConsoleKeyInfo key)
    {
        _pending.Add(key);
        _text += key.KeyChar;
        if (IsComplete(out var result))
        {
            Clear();
            return result != null ? [result] : [];
        }
        if (_text.Length < Longest && IsBeginning) return [];
        _pending.RemoveAt(_pending.Count - 1);
        if (_pending.Count == 0)
        {
            Clear();
            return [new KeyEvent(key)];
        }
        return [.. Flush(), .. Add(key)];
    }

    public List<EventBase> Flush()
    {
        List<EventBase> keys = [.. _pending.Select(k => new KeyEvent(k))];
        Clear();
        return keys;
    }

    private bool IsBeginning => MouseBeginning.IsMatch(_text) || KeyBeginning.IsMatch(_text);

    private bool IsComplete(out EventBase? result)
    {
        var mouse = Mouse.Match(_text);
        var key = Key.Match(_text);
        result = mouse.Success ? ToMouseEvent(mouse) : key.Success ? ToKeyEvent(key) : null;
        return mouse.Success || key.Success;
    }

    private void Clear()
    {
        _pending.Clear();
        _text = "";
    }

    private static KeyEvent? ToKeyEvent(Match match)
    {
        var modifiers = match.Groups["modifiers"];
        var key = KeyCode.ToKey(int.Parse(match.Groups["code"].Value), modifiers.Success ? int.Parse(modifiers.Value) : KeyCode.NoModifiers);
        return key != null ? new KeyEvent(key.Value) : null;
    }

    private static MouseEvent? ToMouseEvent(Match match)
    {
        var code = int.Parse(match.Groups[1].Value);
        var wheel = (code & 64) != 0;
        if (wheel && (code & 3) > 1) return null;
        var button = (code & 3) switch { 0 => MouseButton.Left, 1 => MouseButton.Middle, 2 => MouseButton.Right, _ => MouseButton.None };
        var moved = (code & 32) != 0;
        if (!wheel && !moved && button == MouseButton.None) return null;
        return new MouseEvent
        {
            Action = wheel ? MouseAction.Wheel : moved ? (button == MouseButton.None ? MouseAction.Move : MouseAction.Drag) : match.Groups[4].Value == "M" ? MouseAction.Press : MouseAction.Release,
            Button = wheel ? MouseButton.None : button,
            Wheel = !wheel ? 0 : (code & 1) == 0 ? -ConsoleInput.RowsPerWheelStep : ConsoleInput.RowsPerWheelStep,
            Modifiers = ((code & 4) != 0 ? ConsoleModifiers.Shift : 0) | ((code & 8) != 0 ? ConsoleModifiers.Alt : 0) | ((code & 16) != 0 ? ConsoleModifiers.Control : 0),
            ScreenX = int.Parse(match.Groups[2].Value) - 1,
            ScreenY = int.Parse(match.Groups[3].Value) - 1,
        };
    }
}
