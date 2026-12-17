using Lantern.Tui.Working;

namespace Lantern.Tui.Tests;

public class ComponentTests
{
    [Fact]
    public void Table_cells_have_specifiers_of_their_own()
    {
        Item[] items = [new("one", "bad"), new("two", "good")];
        var table = new Table<Item>("", "selected:bg-#000001 selected:fg-#000002 bad:fg-#000003", () => items, i => i.Name, new Column<Item>("", 0, i => i.Name), new Column<Item>("", 6, i => i.Detail, i => i.Detail));
        var terminal = new Terminal(table, 20, 4).Focus().Draw();
        Assert.Contains("38;2;0;0;2", terminal[1, 1].Style);
        Assert.Contains("38;2;0;0;3", terminal[13, 1].Style);
        Assert.Contains("48;2;0;0;1", terminal[13, 1].Style);
    }

    private record Item(string Name, string Detail);

    private static Table<Item> Table(List<Item> items) => new("table", "selected:bg-#000001 inactive:bg-#000002 hover:bg-#000003", () => items, i => i.Name,
        new("Name", 0, i => i.Name), new("Detail", Column<Item>.Fit, i => i.Detail, Right: true));

    private static List<Item> Items(int count) => [.. Enumerable.Range(1, count).Select(i => new Item($"item {i}", new string('#', i)))];

    [Fact]
    public void Table_selects_scrolls_and_keeps_the_item()
    {
        var items = Items(5);
        Item? entered = null;
        var table = Table(items);
        table.OnEnter = i => entered = i;
        var terminal = new Terminal(table, 20, 4).Draw();
        Assert.Equal(" Name        Detail\n item 1           #\n item 2          ##\n item 3         ###", terminal.Text);
        Assert.Contains("48;2;0;0;2", terminal[0, 1].Style);

        terminal.Tree.FocusFirst();
        foreach (var _ in Enumerable.Range(0, 9)) terminal.Press(ConsoleKey.DownArrow);
        Assert.Equal("item 5", table.Selected!.Name);
        Assert.Contains("item 5", terminal.Row(3));
        Assert.Contains("48;2;0;0;1", terminal[0, 3].Style);

        terminal.Click(1, 2);
        Assert.Equal("item 4", table.Selected!.Name);
        Assert.Null(entered);
        terminal.Click(1, 2);
        Assert.Equal("item 4", entered!.Name);
        items.RemoveAt(0);
        terminal.Draw();
        Assert.Equal("item 4", table.Selected!.Name);

        terminal.Click(1, 0);
        Assert.Equal("item 4", table.Selected!.Name);
        terminal.Mouse(MouseAction.Move, 1, 1);
        Assert.Contains("48;2;0;0;3", terminal[0, 1].Style);
    }

    [Fact]
    public void Table_can_be_a_menu()
    {
        var entered = "";
        var items = Items(3);
        var table = new ChoiceList<Item>("", "", () => items, i => i.Name, new Column<Item>("", 0, i => i.Name)) { OnEnter = i => entered = i.Name };
        var terminal = new Terminal(table, 20, 3).Draw();
        Assert.Equal(3, table.MeasureHeight(20));
        terminal.Tree.FocusFirst();
        terminal.Press(ConsoleKey.UpArrow);
        Assert.Equal("item 3", table.Selected!.Name);
        terminal.Click(1, 0);
        Assert.Equal("item 1", entered);
    }

    [Fact]
    public void Form_edits_values()
    {
        var (name, size, on, error) = ("a", 5.0, false, "");
        FormField[] fields =
        [
            FormField.Text("Name", "help", () => name, v => name = v),
            FormField.Number("Size", "a number", () => size, v => size = v, 0, 10, 1),
            FormField.Toggle("On", "yes or no", () => on, v => on = v),
        ];
        var form = new Form("form", "selected:bg-#000001 editor:bg-#000002", () => fields, e => error = e) { LabelWidth = 8 };
        var terminal = new Terminal(form, 30, 6).Draw();
        terminal.Tree.FocusFirst();
        terminal.Press(ConsoleKey.Enter);
        Assert.Contains("48;2;0;0;2", terminal[8, 0].Style);
        terminal.Press(ConsoleKey.B, 'b');
        terminal.Press(ConsoleKey.Enter);
        Assert.Equal("ab", name);

        terminal.Click(1, 1);
        Assert.Equal(" Name   ab\n Size   5 ◂ ▸\n On     off\n\n\n a number", terminal.Text);
        terminal.Click(12, 1);
        Assert.Equal(6, size);
        terminal.Press(ConsoleKey.LeftArrow);
        Assert.Equal(5, size);

        terminal.Press(ConsoleKey.Enter);
        terminal.Press(ConsoleKey.D9, '9');
        terminal.Click(1, 2);
        Assert.Contains("from 0 to 10", error);
        Assert.Equal(5, size);
        terminal.Press(ConsoleKey.Escape);
        terminal.Click(2, 2);
        terminal.Press(ConsoleKey.Spacebar, ' ');
        Assert.True(on);
    }

    [Fact]
    public void Tabs_are_chosen_by_click()
    {
        var chosen = -1;
        var tabs = new TabBar("tabs", "active:bg-#000001 hover:bg-#000002", "One", "Two") { ShowNumbers = true, OnSelected = i => chosen = i };
        var terminal = new Terminal(tabs, 30, 1).Draw();
        Assert.Equal(" 1 One  2 Two", terminal.Text);
        terminal.Mouse(MouseAction.Move, 8, 0);
        Assert.Contains("48;2;0;0;1", terminal[6, 0].Style);
        Assert.Contains("48;2;0;0;2", terminal[7, 0].Style);
        terminal.Click(20, 0);
        Assert.Equal(-1, chosen);
        terminal.Click(8, 0);
        Assert.Equal((1, 1), (chosen, tabs.Selected));
        Assert.Contains("48;2;0;0;1", terminal[7, 0].Style);
    }

    [Fact]
    public void Tabs_are_selected_with_numbers_and_function_keys()
    {
        var chosen = new List<int>();
        var tabs = new TabBar("tabs", "", "One", "Two") { OnSelected = chosen.Add };
        bool Press(ConsoleKey key, char character = '\0') => tabs.TrySelect(new ConsoleKeyInfo(character, key, false, false, false));
        Assert.True(Press(ConsoleKey.D2, '2'));
        Assert.Equal(1, tabs.Selected);
        Assert.True(Press(ConsoleKey.F1));
        Assert.Equal(0, tabs.Selected);
        Assert.False(Press(ConsoleKey.D3, '3'));
        Assert.False(Press(ConsoleKey.F3));
        Assert.False(Press(ConsoleKey.D0, '0'));
        Assert.False(Press(ConsoleKey.A, 'a'));
        Assert.Equal([1, 0], chosen);
    }

    [Fact]
    public void Small_windows_are_refused()
    {
        MinimumSizePanel Panel() => new("", "", 20, 5, new Label("", "") { Text = "fits" });
        Assert.Equal("fits", new Terminal(Panel(), 20, 5).Draw().Text);
        Assert.Contains("It is 60 x 4 and has to be at least 20 x 5.", new Terminal(Panel(), 60, 4).Draw().Text);
    }

    [Fact]
    public void Notices_go_away()
    {
        var notice = new Notice("", "fg-#000001 error:fg-#000002");
        var terminal = new Terminal(notice).Draw();
        Assert.Equal("", terminal.Text);
        notice.Show("wrong", error: true);
        terminal.Draw();
        Assert.Equal("wrong", terminal.Text);
        Assert.Contains("38;2;0;0;2", terminal[0, 0].Style);
        notice.Duration = TimeSpan.Zero;
        Assert.Equal("", terminal.Draw().Text);
    }

    [Fact]
    public void Switch_panels_show_the_child_with_the_id()
    {
        var pages = new SwitchPanel { Children = { new Label("a") { Text = "first" }, new Label("b") { Text = "second" }, new Label("c") { Text = "third" } } };
        var terminal = new Terminal(pages).Draw();
        Assert.Equal("first", terminal.Text);
        Assert.Equal(pages.Children[2], pages.Switch("c"));
        Assert.Equal("third", terminal.Draw().Text);
        Assert.Null(pages.Switch("nobody"));
        Assert.Equal("third", terminal.Draw().Text);
        pages.Children.RemoveAt(2);
        Assert.Equal("first", terminal.Draw().Text);
    }

    [Fact]
    public void Lists_scroll_with_the_wheel_without_changing_the_selection()
    {
        string[] names = [.. Enumerable.Range(1, 9).Select(i => $"item {i}")];
        FormField[] fields = [.. names.Select(n => FormField.Text(n, "", () => "", _ => { }))];
        var options = new OptionsList { Options = [.. names.Select(n => OptionsList.Option.Create(n))], SelectedIndex = 0 };
        var table = new ChoiceList<string>("", "", () => names, n => n, new Column<string>("", 0, n => n));
        var form = new Form("", "", () => fields, _ => { });
        foreach (var list in new ListView[] { options, table, form })
        {
            var terminal = new Terminal(list, 40, 5).Focus().Draw();
            Assert.True(terminal.Mouse(MouseAction.Wheel, 1, 0, 3).Handled);
            Assert.Contains("item 4", terminal.Row(0));
            terminal.Press(ConsoleKey.DownArrow);
            Assert.Contains("item 2", terminal.Row(0));
        }
        Assert.Equal((1, "item 2"), (options.SelectedIndex, table.Selected));
    }

    [Fact]
    public void Form_shows_the_end_of_a_long_value_while_it_is_edited()
    {
        FormField[] fields = [FormField.Text("Path", "", () => "C:/a/very long/path", _ => { })];
        var terminal = new Terminal(new Form("", "", () => fields, _ => { }) { LabelWidth = 6 }, 18, 3).Focus().Draw();
        terminal.Press(ConsoleKey.Enter);
        Assert.Contains("long/path", terminal.Draw().Row(0));
    }

    [Fact]
    public void Text_breaks_between_words_everywhere()
    {
        Assert.Equal("Save\nall", new Terminal(new Button { Text = "Save all" }, 7, 3).Draw().Text);
        Assert.Equal("Save\nall", new Terminal(new Label { Text = "Save all" }, 7, 3).Draw().Text);
        Assert.Equal("Save\nall", new Terminal(new TextBox { Text = "Save all" }, 7, 3).Draw().Text);
        Assert.Equal("Save\nall", new Terminal(new TextBox { Placeholder = "Save all" }, 7, 3).Draw().Text);
    }

    [Fact]
    public void The_cursor_of_a_text_box_goes_through_wrapped_rows()
    {
        var box = new TextBox { Text = "aaaaaaa bb\ncccc " };
        var terminal = new Terminal(box, 6, 8).Focus().Draw();
        Assert.Equal("aaaaa\naa bb\ncccc", terminal.Text);
        Assert.Equal((5, 2), terminal.Cursor);
        terminal.Press(ConsoleKey.UpArrow);
        Assert.Equal((5, 1), terminal.Cursor);
        terminal.Press(ConsoleKey.UpArrow);
        Assert.Equal((4, 0), terminal.Cursor);
        Assert.False(terminal.Press(ConsoleKey.UpArrow).Handled);
    }

    [Fact]
    public void Text_boxes_keep_all_text_however_it_is_wrapped()
    {
        var random = new Random(7);
        string[] parts = ["a", "bcd", " ", "  ", "\n", "日本", "🎄", "e\u0301"];
        for (var i = 0; i < 500; i++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(12)).Select(_ => parts[random.Next(parts.Length)]));
            var lines = TextLayout.Wrap([new TextSpan(text)], random.Next(1, 8), keepLastBreak: true);
            var map = new TextMap(lines, 0);
            Assert.Equal(text, map.Text);
            Assert.Equal(lines.Count - 1, map[text.Length].Row);
        }
    }

    [Fact]
    public void Errors_of_workers_are_reported()
    {
        var workers = new WorkQueue();
        workers.Enqueue(() => throw new InvalidOperationException("lost"));
        Assert.Equal("lost", Assert.Throws<InvalidOperationException>(() => UpdateUntilFinished(workers)).Message);

        var reported = new List<string>();
        workers.OnError = e => reported.Add(e.Message);
        workers.Enqueue(() => throw new InvalidOperationException("seen"));
        UpdateUntilFinished(workers);
        Assert.Equal(["seen"], reported);
    }

    private static void UpdateUntilFinished(WorkQueue workers)
    {
        var last = workers.Enqueue(() => Thread.Sleep(50));
        while (!last.Finished)
        {
            workers.Update();
            Thread.Sleep(5);
        }
        workers.Update();
    }
}
