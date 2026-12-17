using Lantern.Tui.Input;

namespace Lantern.Tui.Tests;

public class MouseTests
{
    private class Probe(bool handles) : TuiComponent
    {
        public List<string> Events { get; } = [];
        public override void OnMouse(MouseEvent e)
        {
            Events.Add($"{e.Action} {e.X},{e.Y} x{e.Clicks}");
            e.Handled = handles;
        }
    }

    [Fact]
    public void Events_go_to_the_innermost_component_first()
    {
        var pressed = 0;
        var button = new Button("button", "") { Text = "ok", Command = () => pressed++ };
        var probe = new Probe(false);
        var root = new DockPanel { Top = new BorderPanel { Child = button, PHeight = 50 }, Fill = probe };
        var terminal = new Terminal(root).Draw();

        Assert.True(terminal.Click(2, 1).Handled);
        Assert.Equal(1, pressed);
        Assert.True(button.Focused);
        Assert.False(terminal.Click(3, 6).Handled);
        Assert.Equal(["Press 3,1 x1", "Release 3,1 x1"], probe.Events);

        button.Disabled = true;
        terminal.Draw().Click(2, 1);
        Assert.Equal(1, pressed);
    }

    [Fact]
    public void Dragging_stays_with_the_pressed_component()
    {
        var (left, right) = (new Probe(true) { PWidth = 50 }, new Probe(true));
        var terminal = new Terminal(new DockPanel { Left = left, Fill = right }).Draw();
        terminal.Mouse(MouseAction.Press, 5, 5);
        terminal.Mouse(MouseAction.Drag, 30, 5);
        terminal.Mouse(MouseAction.Release, 30, 5);
        Assert.Equal(["Press 5,5 x1", "Drag 30,5 x1", "Release 30,5 x1"], left.Events);
        Assert.Empty(right.Events);
    }

    [Fact]
    public void Hovered_components_use_the_hover_style()
    {
        var button = new Button("a", "bg-#000001 hover:bg-#000002 focus:fg-#000003 focus:bg-#000004") { Text = "a" };
        var box = new BorderPanel("", "fg-border-#000005 hover:fg-border-#000006") { Child = button, PHeight = 50 };
        var terminal = new Terminal(new DockPanel { Top = box, Fill = new Probe(false) }).Draw();
        string Style(int x, int y) => terminal[x, y].Style;

        terminal.Mouse(MouseAction.Move, 1, 1);
        Assert.Equal(new Point(0, 0), button.Pointer);
        Assert.Contains("48;2;0;0;2", Style(1, 1));
        Assert.Contains("38;2;0;0;6", Style(0, 0));
        terminal.Mouse(MouseAction.Move, 0, 0);
        Assert.Contains("48;2;0;0;1", Style(1, 1));
        Assert.Contains("38;2;0;0;6", Style(0, 0));
        terminal.Mouse(MouseAction.Move, 0, 9);
        Assert.Contains("38;2;0;0;5", Style(0, 0));
        Assert.False(box.Hovered);

        terminal.Click(1, 1);
        Assert.Contains("48;2;0;0;4", Style(1, 1));
        button.Disabled = true;
        Assert.Contains("48;2;0;0;1", terminal.Draw()[1, 1].Style);

        button.Disabled = false;
        terminal.Tree.ForgetPointer();
        Assert.False(button.Hovered || box.Hovered);
    }

    [Fact]
    public void Hover_follows_what_moves_below_the_pointer()
    {
        var panel = new ScrollPanel { VisibleChildren = { new Label("", "") { Text = "1\n2\n3\n4\n5\n6\n7\n8\n9\n10\n11\n12" }, new Label("", "") { Text = "x" } } };
        var terminal = new Terminal(panel, 10, 4).Draw();
        terminal.Mouse(MouseAction.Move, 0, 3);
        Assert.True(panel.VisibleChildren[0].Hovered);
        panel.ScrollToEnd();
        terminal.Draw().Draw();
        Assert.False(panel.VisibleChildren[0].Hovered);
        Assert.True(panel.VisibleChildren[1].Hovered);
    }

    [Fact]
    public void Lists_highlight_the_option_under_the_pointer()
    {
        var list = new OptionsList("", "hover:bg-#000001 hover:fg-#000002 selected:bg-#000003") { Options = [OptionsList.Option.Create("a", 1), OptionsList.Option.Create("b", 2)], SelectedIndex = 0 };
        var terminal = new Terminal(list).Draw();
        terminal.Mouse(MouseAction.Move, 5, 1);
        Assert.Contains("48;2;0;0;3", terminal[0, 0].Style);
        Assert.Contains("48;2;0;0;1", terminal[0, 1].Style);
        Assert.DoesNotContain("48;2;0;0;1", terminal[0, 2].Style);
        terminal.Mouse(MouseAction.Move, 5, 0);
        Assert.Contains("48;2;0;0;3", terminal[0, 0].Style);
        Assert.Contains("38;2;0;0;2", terminal[0, 0].Style);
    }

    [Fact]
    public void Two_presses_at_the_same_place_are_a_double_click()
    {
        var probe = new Probe(true);
        var terminal = new Terminal(probe).Draw();
        foreach (var x in (int[])[4, 4, 5]) terminal.Mouse(MouseAction.Press, x, 0);
        Assert.Equal(["Press 4,0 x1", "Press 4,0 x2", "Press 5,0 x1"], probe.Events);
    }

    [Fact]
    public void Checkboxes_toggle()
    {
        var box = new Checkbox("box", "") { Text = "yes" };
        var terminal = new Terminal(box).Draw();
        terminal.Click(0, 0);
        Assert.True(box.IsChecked);
        Assert.Equal("[X] yes", terminal.Text);
    }

    internal static string Describe(EventBase e) => e switch
    {
        KeyEvent k => $"{k.Key.Key}",
        MouseEvent m => $"{m.Action} {m.Button} {m.ScreenX},{m.ScreenY} {m.Wheel} {m.Modifiers}",
        _ => "?"
    };

    [Fact]
    public void Console_records_become_events()
    {
        var mouse = new MouseRecords();
        string? Read(uint buttons, uint flags, short x = 3, short y = 12, uint keys = 0)
        {
            var e = mouse.Read(new ConsoleInputRecord { EventType = ConsoleInputRecord.Mouse, MouseX = x, MouseY = y, Buttons = buttons, MouseFlags = flags, MouseKeyState = keys }, 0, 10);
            return e != null ? Describe(e) : null;
        }

        Assert.Equal("Move None 3,2 0 None", Read(0, 1));
        Assert.Equal("Press Left 3,2 0 None", Read(1, 0));
        Assert.Equal("Drag Left 4,2 0 None", Read(1, 1, 4));
        Assert.Equal("Press Right 3,2 0 None", Read(3, 0));
        Assert.Equal("Release Right 3,2 0 None", Read(1, 0));
        Assert.Equal("Release Left 3,2 0 None", Read(0, 0));
        Assert.Equal("Press Left 3,2 0 None", Read(1, 2));
        Assert.Equal("Release Left 3,2 0 None", Read(0, 0));
        Assert.Equal("Wheel None 3,2 -3 Control", Read(120u << 16, 4, keys: ConsoleInputRecord.LeftControl));
        Assert.Equal("Wheel None 3,2 3 None", Read(unchecked((uint)(-120 << 16)), 4));
        Assert.Null(Read(60u << 16, 4));
        Assert.Equal("Wheel None 3,2 -3 None", Read(60u << 16, 4));
    }

    [Theory]
    [InlineData(1, 'A', 'a', 0u, "A a None")]
    [InlineData(0, 'A', 'a', 0u, null)]
    [InlineData(1, 0x10, '\0', 0x10u, null)]
    [InlineData(1, 9, '\t', 0x10u, "Tab \t Shift")]
    [InlineData(1, 0x26, '\0', 0x100u, "UpArrow \0 None")]
    [InlineData(1, 0x26, '\0', 2u, null)]
    [InlineData(1, 0x26, '\0', 0x102u, "UpArrow \0 Alt")]
    [InlineData(0, 0x12, 'é', 0u, "18 é None")]
    [InlineData(1, 'C', '\u0003', 8u, "C \u0003 Control")]
    public void Console_keys_are_read_like_Console_ReadKey(int down, int code, char character, uint state, string? expected)
    {
        var key = WindowsInput.ToKey(new ConsoleInputRecord { EventType = ConsoleInputRecord.Key, KeyDown = down, KeyCode = (ushort)code, Character = character, KeyState = state });
        Assert.Equal(expected, key != null ? $"{key.Value.Key} {key.Value.KeyChar} {key.Value.Modifiers}" : null);
    }
}
