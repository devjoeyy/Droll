using Lantern.Tui.Input;

namespace Lantern.Tui.Tests;

public class TerminalSequenceTests
{
    private static List<EventBase> Parse(string text)
    {
        var sequences = new TerminalSequences();
        var events = text.SelectMany(c => sequences.Add(new ConsoleKeyInfo(c, c == '\u001b' ? ConsoleKey.Escape : char.IsAsciiLetter(c) ? (ConsoleKey)char.ToUpperInvariant(c) : ConsoleKey.None, false, false, false))).ToList();
        return [.. events, .. sequences.Flush()];
    }

    [Theory]
    [InlineData("\u001b[<0;10;5M", "Press Left 9,4 0 None")]
    [InlineData("\u001b[<0;10;5m", "Release Left 9,4 0 None")]
    [InlineData("\u001b[<34;300;5M", "Drag Right 299,4 0 None")]
    [InlineData("\u001b[<64;1;1M\u001b[<81;1;1M", "Wheel None 0,0 -3 None | Wheel None 0,0 3 Control")]
    [InlineData("a\u001b[<0;1;1Mb", "A | Press Left 0,0 0 None | B")]
    [InlineData("\u001b", "Escape")]
    [InlineData("\u001ba", "Escape | A")]
    [InlineData("\u001b\u001b[<0;1;1M", "Escape | Press Left 0,0 0 None")]
    [InlineData("\u001b[<0;1x", "Escape | None | None | None | None | None | X")]
    [InlineData("\u001b[<66;1;1M", "")]
    [InlineData("\u001b[<35;7;3M", "Move None 6,2 0 None")]
    public void Mouse_codes_become_mouse_events(string text, string expected) => Assert.Equal(expected, string.Join(" | ", Parse(text).Select(MouseTests.Describe)));

    [Theory]
    [InlineData("\u001b[13;2u", ConsoleKey.Enter, '\r', ConsoleModifiers.Shift)]
    [InlineData("\u001b[13;4u", ConsoleKey.Enter, '\r', ConsoleModifiers.Shift | ConsoleModifiers.Alt)]
    [InlineData("\u001b[13u", ConsoleKey.Enter, '\r', ConsoleModifiers.None)]
    [InlineData("\u001b[9;2u", ConsoleKey.Tab, '\t', ConsoleModifiers.Shift)]
    [InlineData("\u001b[97;2u", ConsoleKey.A, 'A', ConsoleModifiers.Shift)]
    [InlineData("\u001b[99;5u", ConsoleKey.C, '\u0003', ConsoleModifiers.Control)]
    public void Key_codes_become_key_events(string text, ConsoleKey key, char character, ConsoleModifiers modifiers)
    {
        var pressed = Assert.IsType<KeyEvent>(Assert.Single(Parse(text))).Key;
        Assert.Equal((key, character, modifiers), (pressed.Key, pressed.KeyChar, pressed.Modifiers));
    }

    [Theory]
    [InlineData("\u001b[57441;2u", "")]
    [InlineData("a\u001b[13;2ub", "A | Enter | B")]
    [InlineData("\u001b[13;2", "Escape | None | None | None | None | None")]
    [InlineData("\u001b[13;2x", "Escape | None | None | None | None | None | X")]
    public void Unknown_and_unfinished_key_codes(string text, string expected) => Assert.Equal(expected, string.Join(" | ", Parse(text).Select(MouseTests.Describe)));

    [Fact]
    public void Shift_enter_starts_a_new_line()
    {
        var box = new TextBox("box", "") { Text = "one" };
        var terminal = new Terminal(box).Focus();
        foreach (var e in Parse("\u001b[13;2u")) terminal.Tree.Handle(e);
        Assert.Equal("one\n", box.Text);
    }
}
