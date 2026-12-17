namespace Lantern.Tui.Tests;

public class SelectionTests
{
    private class FakeClipboard : IClipboard
    {
        public string? Text { get; set; }
        public void SetText(string text) => Text = text;
        public string? GetText() => Text;
    }

    private class Rows(params TextLine[] lines) : LineView
    {
        protected override IEnumerable<TextLine> Render(int width) => lines;
    }

    private readonly FakeClipboard _clipboard = new();

    public SelectionTests() => Clipboard.Current = _clipboard;

    private static string Selected(Terminal terminal) => terminal.WithBackground(LineView.DefaultSelection.Background!.Value);

    private string? Copy(Terminal terminal)
    {
        _clipboard.Text = null;
        terminal.Press(ConsoleKey.C, '\u0003', control: true);
        return _clipboard.Text;
    }

    [Fact]
    public void Dragging_selects_text_but_not_the_border()
    {
        var terminal = new Terminal(new BorderPanel("", "border") { Child = new Label("", "") { Text = "one two three" } }, 20, 4).Draw();
        terminal.Drag(5, 1, 7, 1);
        Assert.Equal("two", Selected(terminal));
        Assert.Equal("two", Copy(terminal));
        Assert.Equal("", Selected(terminal));
        Assert.False(terminal.Press(ConsoleKey.C, '\u0003', control: true).Handled);

        terminal.Drag(7, 1, 0, 0);
        Assert.Equal("one two", Selected(terminal));
        terminal.Drag(5, 1, 19, 3);
        Assert.Equal("two three", Copy(terminal));
    }

    [Fact]
    public void A_click_selects_nothing_and_takes_the_selection_away()
    {
        var terminal = new Terminal(new Label("", "") { Text = "one two" }).Draw();
        terminal.Drag(0, 0, 2, 0);
        terminal.Click(5, 0);
        Assert.Equal("", Selected(terminal));
        Assert.Null(Copy(terminal));
    }

    [Fact]
    public void Wrapped_lines_are_copied_like_they_were_written()
    {
        var terminal = new Terminal(new Label("", "") { Text = "aaa bbb ccc\n\nhttps://example.com" }, 8, 8).Draw();
        Assert.Equal("aaa bbb\nccc\n\nhttps://\nexample.\ncom", terminal.Text);
        terminal.Drag(0, 0, 7, 5);
        Assert.Equal("aaa bbb ccc\n\nhttps://example.com", Copy(terminal));
    }

    [Fact]
    public void Two_clicks_select_a_word_and_three_a_line()
    {
        var terminal = new Terminal(new Label("", "") { Text = "one two_2 three four\nfive" }, 12, 5).Draw();
        terminal.Click(5, 0);
        terminal.Click(5, 0);
        Assert.Equal("two_2", Selected(terminal));
        terminal.Click(5, 0);
        Assert.Equal("one two_2 three four", Copy(terminal));

        terminal.Click(9, 0);
        terminal.Click(1, 1);
        terminal.Mouse(MouseAction.Press, 1, 1);
        terminal.Mouse(MouseAction.Drag, 7, 1);
        Assert.Equal("three four", Copy(terminal));
    }

    [Fact]
    public void Decoration_is_left_out()
    {
        var rows = new Rows(
            new TextLine([TextSpan.Decor(" 1 "), new TextSpan("first"), new TextSpan(" part")]),
            TextLine.Decor("--- only for the looks ---"),
            new TextLine([TextSpan.Decor(" 2 ")]),
            new TextLine([TextSpan.Decor(" 3 "), TextSpan.Clip("a long text that does not fit", 8)])) { Indent = 1 };
        var terminal = new Terminal(rows, 30, 6).Draw();
        Assert.Equal("  3 a long …", terminal.Row(3));
        terminal.Drag(0, 0, 25, 3);
        Assert.Equal("first part \n \na long …", Selected(terminal));
        Assert.Equal("first part\n\na long text that does not fit", Copy(terminal));
        terminal.Drag(4, 3, 9, 3);
        Assert.Equal("a long", Copy(terminal));
    }

    [Fact]
    public void Markdown_is_copied_without_its_decoration()
    {
        var markdown = new Markdown("", "") { Text = "# Title\n\n- some words that wrap\n- more\n\n```csharp\nif (a)\n    b();\n```" };
        var terminal = new Terminal(markdown, 16, 12).Draw();
        terminal.Drag(0, 0, 15, 11);
        Assert.Equal("Title\n\n• some words that wrap\n• more\n\nif (a)\n    b();", Copy(terminal));
    }

    [Fact]
    public void Wide_characters_are_selected_as_a_whole()
    {
        var terminal = new Terminal(new Label("", "") { Text = "a🎄b日本" }).Draw();
        terminal.Drag(2, 0, 4, 0);
        Assert.Equal("🎄b日", Copy(terminal));
    }

    private static FollowNewContentPanel Panel(params TuiComponent[] children)
    {
        var panel = new FollowNewContentPanel { Spacing = 1 };
        panel.VisibleChildren.AddRange(children);
        return panel;
    }

    private static Label Numbers(int from, int to) => new("", "") { Text = string.Join('\n', Enumerable.Range(from, to - from + 1).Select(i => $"row {i}")) };

    [Fact]
    public void A_scroll_panel_selects_over_its_children()
    {
        var terminal = new Terminal(Panel(new Label("", "") { Text = "first" }, new Label("", "") { Text = "second" }, new Label("", "") { Text = "third" }), 20, 8).Draw();
        terminal.Drag(2, 0, 1, 4);
        Assert.Equal("rst\nsecond\nth", Selected(terminal));
        Assert.Equal("rst\n\nsecond\n\nth", Copy(terminal));
        terminal.Drag(3, 3, 3, 0);
        Assert.Equal("st\n\nsecond", Copy(terminal));
        terminal.Drag(3, 7, 0, 4);
        Assert.Equal("third", Copy(terminal));
    }

    [Fact]
    public void Dragging_out_of_a_panel_scrolls_it()
    {
        var panel = Panel(Numbers(1, 30));
        var terminal = new Terminal(new BorderPanel("", "border") { Child = panel }, 20, 7).Draw();
        panel.ScrollToStart();
        terminal.Draw();
        terminal.Mouse(MouseAction.Press, 1, 1);
        terminal.Mouse(MouseAction.Drag, 6, 6);
        for (var i = 0; i < 40; i++)
        {
            terminal.Tree.Update((int)TimeSpan.TicksPerSecond / 10);
            terminal.Draw();
        }
        terminal.Mouse(MouseAction.Release, 6, 6);
        Assert.Equal(0, panel.RowsBelow);
        Assert.Equal(string.Join('\n', Enumerable.Range(1, 30).Select(i => $"row {i}")), Copy(terminal));
    }

    [Fact]
    public void Text_that_arrives_does_not_move_the_selection()
    {
        var answer = new Markdown("", "") { Text = "one two three" };
        var panel = Panel(Numbers(1, 4), answer);
        var terminal = new Terminal(panel, 20, 6).Draw();
        terminal.Drag(0, 5, 6, 5);
        Assert.Equal("one two", Selected(terminal));
        answer.Append(" four\n\nfive\n\nsix");
        panel.VisibleChildren.Add(new Label("", "") { Text = "more" });
        terminal.Draw();
        Assert.StartsWith("one two three four", terminal.Row(5));
        Assert.Equal("one two", Selected(terminal));
        Assert.True(panel.RowsBelow > 0);

        panel.ScrollToEnd();
        terminal.Draw();
        Assert.StartsWith("more", terminal.Row(5));
        Assert.Equal("one two", Copy(terminal));
    }

    [Fact]
    public void Text_that_changes_is_not_selected_any_more()
    {
        var label = new Label("", "") { Text = "one two" };
        var terminal = new Terminal(label).Draw();
        terminal.Drag(0, 0, 2, 0);
        label.Text = "one";
        Assert.Equal("one", Selected(terminal.Draw()));
        label.Text = "something else";
        Assert.Equal("", Selected(terminal.Draw()));
        Assert.Null(Copy(terminal.Draw()));

        var panel = Panel(label, new Label("", "") { Text = "x" });
        terminal = new Terminal(panel).Draw();
        terminal.Drag(0, 0, 0, 2);
        panel.VisibleChildren.RemoveAt(1);
        Assert.Equal("", Selected(terminal.Draw().Draw()));
    }

    [Fact]
    public void Keys_change_the_selection()
    {
        var terminal = new Terminal(Panel(new Label("", "") { Text = "one two\nthree" }, new Label("", "") { Text = "four" }), 20, 8).Draw();
        terminal.Drag(4, 0, 6, 0);
        terminal.Press(ConsoleKey.LeftArrow, shift: true);
        Assert.Equal("tw", Selected(terminal));
        terminal.Press(ConsoleKey.DownArrow, shift: true);
        Assert.Equal("two \nthree", Selected(terminal));
        terminal.Press(ConsoleKey.DownArrow, shift: true);
        Assert.Equal("two\nthree\n\nfour", Copy(terminal));

        terminal.Drag(4, 0, 6, 0);
        terminal.Press(ConsoleKey.LeftArrow, shift: true, control: true);
        terminal.Press(ConsoleKey.LeftArrow, shift: true, control: true);
        Assert.Equal("one ", Selected(terminal));
        Assert.True(terminal.Press(ConsoleKey.Escape).Handled);
        Assert.Equal("", Selected(terminal));
        Assert.False(terminal.Press(ConsoleKey.Escape).Handled);
    }

    [Fact]
    public void A_button_below_the_pointer_still_works()
    {
        var pressed = 0;
        var terminal = new Terminal(Panel(new Label("", "") { Text = "text" }, new Button("", "") { Text = "ok", Command = () => pressed++ })).Draw();
        terminal.Click(0, 2);
        Assert.Equal(1, pressed);
        terminal.Drag(0, 0, 0, 2);
        Assert.Equal(1, pressed);
    }

    private static (TextBox Box, Terminal Terminal) Edit(string text, int width = 20, int height = 5)
    {
        var box = new TextBox("", "") { Text = text };
        return (box, new Terminal(box, width, height).Focus().Draw());
    }

    [Fact]
    public void Text_boxes_select_with_the_mouse()
    {
        var (box, terminal) = Edit("one two\nthree");
        terminal.Drag(4, 0, 6, 0);
        Assert.Equal("two", Selected(terminal));
        Assert.Equal("two", Copy(terminal));
        Assert.Equal("two", box.SelectedText);
        terminal.Drag(2, 1, 4, 0);
        Assert.Equal("two\nthr", box.SelectedText);
        Assert.Equal(4, box.Cursor);
        terminal.Press(ConsoleKey.X, 'x');
        Assert.Equal("one xee", box.Text);

        terminal.Click(5, 0);
        terminal.Click(5, 0);
        Assert.Equal("xee", box.SelectedText);
        terminal.Click(5, 0);
        Assert.Equal("one xee", box.SelectedText);
        terminal.Click(1, 0);
        Assert.Null(box.SelectedText);
        Assert.Equal(1, box.Cursor);
    }

    [Fact]
    public void Text_boxes_scroll_while_dragging()
    {
        var (box, terminal) = Edit("1\n2\n3\n4\n5\n6", 10, 2);
        box.Cursor = 0;
        terminal.Draw();
        terminal.Mouse(MouseAction.Press, 0, 0);
        terminal.Mouse(MouseAction.Drag, 0, 1);
        Assert.Equal("1\n2", box.SelectedText);
        terminal.Mouse(MouseAction.Drag, 0, 2);
        Assert.Equal("1\n2\n3", box.SelectedText);
        for (var i = 0; i < 5; i++) terminal.Draw((int)TimeSpan.TicksPerSecond);
        Assert.Equal("1\n2\n3\n4\n5\n6", box.SelectedText);
    }

    [Fact]
    public void Text_boxes_select_with_the_keys()
    {
        var (box, terminal) = Edit("one two");
        terminal.Press(ConsoleKey.LeftArrow, shift: true);
        terminal.Press(ConsoleKey.LeftArrow, shift: true);
        Assert.Equal("wo", box.SelectedText);
        terminal.Press(ConsoleKey.LeftArrow);
        Assert.Null(box.SelectedText);
        Assert.Equal(5, box.Cursor);
        terminal.Press(ConsoleKey.Home, shift: true);
        Assert.Equal("one t", box.SelectedText);
        terminal.Press(ConsoleKey.End, shift: true);
        Assert.Equal("wo", box.SelectedText);
        terminal.Press(ConsoleKey.LeftArrow, control: true);
        Assert.Equal(4, box.Cursor);
        terminal.Press(ConsoleKey.UpArrow, shift: true);
        Assert.Equal("one ", box.SelectedText);
        terminal.Press(ConsoleKey.Backspace);
        Assert.Equal("two", box.Text);
        terminal.Press(ConsoleKey.A, '\u0001', control: true);
        Assert.Equal("two", box.SelectedText);
    }

    [Fact]
    public void Text_boxes_cut_and_paste()
    {
        var changes = 0;
        var (box, terminal) = Edit("one two");
        box.OnChanged = () => changes++;
        terminal.Press(ConsoleKey.LeftArrow, shift: true, control: true);
        terminal.Press(ConsoleKey.X, '\u0018', control: true);
        Assert.Equal(("one ", "two"), (box.Text, _clipboard.Text));
        _clipboard.Text = "a\r\n\tb\u001b🎄";
        terminal.Press(ConsoleKey.V, '\u0016', control: true);
        Assert.Equal("one a\n\tb🎄", box.Text);
        Assert.Equal(box.Text.Length, box.Cursor);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Single_line_text_boxes_scroll_sideways()
    {
        var box = new SingleLineTextBox { Text = "a long path 日本" };
        var terminal = new Terminal(box, 8, 2).Focus().Draw();
        Assert.Equal("th 日本", terminal.Text);
        Assert.Equal((7, 0), terminal.Cursor);
        Assert.Equal(1, box.MeasureHeight(8));
        terminal.Press(ConsoleKey.Home);
        Assert.Equal(("a long p", (0, 0)), (terminal.Text, terminal.Cursor));
        for (var i = 0; i < 8; i++) terminal.Press(ConsoleKey.RightArrow);
        Assert.Equal((" long pa", (7, 0)), (terminal.Text, terminal.Cursor));
        Assert.False(terminal.Press(ConsoleKey.UpArrow).Handled);
        Assert.False(terminal.Mouse(MouseAction.Wheel, 1, 0, 1).Handled);

        terminal.Click(0, 0);
        Assert.Equal(1, box.Cursor);
        terminal.Mouse(MouseAction.Press, 0, 0);
        terminal.Mouse(MouseAction.Drag, 8, 0);
        for (var i = 0; i < 30; i++) terminal.Draw((int)TimeSpan.TicksPerSecond);
        Assert.Equal(" long path 日本", box.SelectedText);
        Assert.Equal("th 日本", terminal.Text);
    }

    [Fact]
    public void Single_line_text_boxes_paste_without_line_breaks()
    {
        var box = new SingleLineTextBox();
        var terminal = new Terminal(box, 20, 1).Focus().Draw();
        _clipboard.Text = "secret\r\nrest\r\n";
        Assert.True(terminal.Mouse(MouseAction.Press, 0, 0, button: MouseButton.Right).Handled);
        Assert.Equal("secret rest", box.Text);
        _clipboard.Text = null;
        terminal.Press(ConsoleKey.V, '\u0016', control: true);
        Assert.Equal("secret rest", box.Text);
    }

    [Fact]
    public void Only_one_thing_is_selected()
    {
        var (box, label) = (new TextBox("", "") { Text = "box" }, new Label("", "") { Text = "label" });
        var copied = "";
        var terminal = new Terminal(new DockPanel { Top = box, Fill = label }, 20, 10);
        box.PHeight = 50;
        terminal.Draw();
        terminal.Tree.OnCopied = t => copied = t;
        terminal.Drag(0, 0, 2, 0);
        terminal.Drag(0, 5, 2, 5);
        Assert.Null(box.SelectedText);
        Assert.Equal("lab", Selected(terminal));
        Assert.True(terminal.Mouse(MouseAction.Press, 0, 0, button: MouseButton.Right).Handled);
        Assert.Equal(("lab", "lab", "box"), (_clipboard.Text, copied, box.Text));

        terminal.Drag(0, 5, 2, 5);
        terminal.Press(ConsoleKey.A, 'a');
        Assert.Equal("", Selected(terminal));
    }

    [Fact]
    public void Releases_tell_whether_it_was_a_click()
    {
        var releases = new List<(bool, int)>();
        var view = new Watcher(releases);
        var terminal = new Terminal(view).Draw();
        terminal.Click(1, 0);
        terminal.Click(1, 0);
        terminal.Drag(2, 0, 3, 0);
        Assert.Equal([(false, 1), (false, 2), (true, 1)], releases);
    }

    private class Watcher(List<(bool, int)> releases) : LineView
    {
        protected override IEnumerable<TextLine> Render(int width) => [new TextLine("some text")];
        public override void OnMouse(MouseEvent e)
        {
            if (e.Action == MouseAction.Release) releases.Add((e.Dragged, e.Clicks));
        }
    }
}
