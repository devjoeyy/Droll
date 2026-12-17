namespace Lantern.Tui.Tests;

public class LayoutTests
{
    private static Canvas Fill(char c) => new(s =>
    {
        for (var y = 0; y < s.Height; y++) s.DrawText(0, y, new string(c, s.Width));
    });

    [Fact]
    public void Components_know_their_place_without_drawing()
    {
        var (top, left, fill) = (new Canvas(_ => { }) { PHeight = 25 }, new Canvas(_ => { }) { PWidth = 30 }, new Canvas(_ => { }));
        var tree = new VisualTree { Root = new DockPanel { Top = top, Fill = new BorderPanel { Child = new DockPanel { Left = left, Fill = fill } } } };
        tree.Layout(42, 20);
        Assert.Equal(new Rect(0, 0, 42, 5), top.ActualRect);
        Assert.Equal(new Rect(1, 6, 12, 13), left.ActualRect);
        Assert.Equal(new Rect(13, 6, 28, 13), fill.ActualRect);
        Assert.Equal(tree.Root, fill.Parent!.Parent!.Parent);

        tree.Layout(22, 8);
        Assert.Equal(new Rect(7, 3, 14, 4), fill.ActualRect);
    }

    [Fact]
    public void The_root_gets_its_part_of_the_screen()
    {
        var root = Fill('#');
        (root.PWidth, root.PHeight) = (50, 50);
        Assert.Equal("#####\n#####", new Terminal(root, 10, 4).Draw().Text);
    }

    [Fact]
    public void Children_are_aligned_and_padded_by_default()
    {
        var child = new Canvas(_ => { }, "pd-25") { PWidth = 50, PHeight = 50 };
        var panel = new SwitchPanel("", "halign-content-right valign-content-center") { Children = { child } };
        new VisualTree { Root = panel }.Layout(40, 16);
        Assert.Equal(new Rect(25, 6, 10, 4), child.ActualRect);
    }

    [Fact]
    public void Children_are_cut_off_at_the_edge_of_their_parent()
    {
        var child = Fill('#');
        var terminal = new Terminal(new Placing(child, c => c.Layout(new Rect(-2, -1, 5, 3))), 10, 4).Draw();
        Assert.Equal(new Rect(-2, -1, 5, 3), child.ActualRect);
        Assert.Equal(new Rect(0, 0, 3, 2), child.VisibleRect);
        Assert.Equal("###\n###", terminal.Text);
    }

    [Fact]
    public void Children_without_an_area_are_not_shown()
    {
        var (shown, button) = (true, new Button("", "") { Text = "ok" });
        var box = new BorderPanel { Child = button };
        var terminal = new Terminal(new Placing(box, c => { if (shown) c.Layout(new Rect(0, 0, 10, 3)); }), 10, 3).Draw();
        Assert.True(box.IsShown && button.IsShown);
        shown = false;
        terminal.Draw();
        Assert.False(box.IsShown || button.IsShown);
        Assert.Equal("", terminal.Text);
        Assert.Empty(terminal.Tree.HitTest(1, 1).OfType<Button>());
    }

    [Fact]
    public void The_last_child_is_on_top()
    {
        var (back, front) = (new Button("", "") { Text = "back" }, new Button("", "") { Text = "up", Command = () => { } });
        var terminal = new Terminal(new Both(back, front), 10, 2).Draw();
        Assert.Equal("upck", terminal.Row(0));
        Assert.Equal(front, terminal.Tree.HitTest(1, 0)[0]);
        Assert.Equal(back, terminal.Tree.HitTest(2, 0)[0]);
    }

    private class Both(TuiComponent back, TuiComponent front) : TuiComponent
    {
        public override List<TuiComponent> VisibleChildren => [back, front];
        protected override void LayoutChildren(Rect area)
        {
            back.Layout(area with { Height = 1 });
            Assert.Equal(area.Width, back.ActualRect.Width);
            front.Layout(new Rect(area.X, area.Y, 2, 1));
        }
    }

    [Fact]
    public void Children_share_a_stack_by_their_percentages()
    {
        var first = new Canvas(_ => { }) { PWidth = 50, PHeight = 25 };
        var second = new Canvas(_ => { }) { PHeight = 50 };
        var stack = new StackPanel("", "halign-content-right valign-content-bottom") { VisibleChildren = { first, second } };
        new VisualTree { Root = new BorderPanel { Child = stack } }.Layout(22, 10);
        Assert.Equal(new Rect(11, 3, 10, 2), first.ActualRect);
        Assert.Equal(new Rect(1, 5, 20, 4), second.ActualRect);
    }

    [Fact]
    public void Automatic_heights_come_first_and_percentages_share_the_rest()
    {
        var text = new Label { Text = "one two three", AutoHeight = true };
        var (small, large) = (new Canvas(_ => { }) { PHeight = 25 }, new Canvas(_ => { }) { PHeight = 75 });
        var stack = new StackPanel { VisibleChildren = { small, text, large } };
        var tree = new VisualTree { Root = stack };
        tree.Layout(20, 9);
        Assert.Equal([new Rect(0, 0, 20, 2), new Rect(0, 2, 20, 1), new Rect(0, 3, 20, 6)], stack.VisibleChildren.Select(c => c.ActualRect));
        tree.Layout(5, 11);
        Assert.Equal([new Rect(0, 0, 5, 2), new Rect(0, 2, 5, 3), new Rect(0, 5, 5, 6)], stack.VisibleChildren.Select(c => c.ActualRect));
        Assert.Equal(5, stack.MeasureHeight(5));
        tree.Layout(5, 2);
        Assert.Equal(3, text.ActualRect.Height);
        Assert.Equal(2, text.VisibleRect.Height);
        Assert.False(large.IsShown);
    }

    [Fact]
    public void Panels_know_the_height_of_their_content()
    {
        var (narrow, wide) = (new Label { Text = "one two three", PWidth = 25, AutoHeight = true }, new Label { Text = "one two three", PWidth = 75 });
        var columns = new StackPanel { Orientation = Orientation.Horizontal, VisibleChildren = { narrow, wide }, AutoHeight = true };
        var dock = new DockPanel { Top = new BorderPanel { Child = columns, AutoHeight = true }, Fill = new Canvas(_ => { }) { Rows = 2 } };
        Assert.Equal(3, columns.MeasureHeight(20));
        Assert.Equal(7, dock.MeasureHeight(22));
        new VisualTree { Root = dock }.Layout(22, 10);
        Assert.Equal(new Rect(1, 1, 5, 3), narrow.ActualRect);
        Assert.Equal(new Rect(6, 1, 15, 3), wide.ActualRect);
        Assert.Equal(new Rect(0, 5, 22, 5), dock.Fill.ActualRect);
    }

    [Fact]
    public void Scrolls_to_what_gets_the_focus()
    {
        var boxes = Enumerable.Range(0, 5).Select(i => new BorderPanel { Child = new TextBox($"box{i}") { Text = $"{i}" } }).ToList();
        var panel = new ScrollPanel { MouseOnly = true, ShowScrollBar = false };
        panel.VisibleChildren.AddRange(boxes);
        var terminal = new Terminal(panel, 10, 7).Focus().Draw();
        Assert.Contains("0", terminal.Row(1));
        terminal.Press(ConsoleKey.Tab, '\t');
        Assert.Contains("0", terminal.Row(1));
        terminal.Press(ConsoleKey.Tab, '\t');
        Assert.Contains("2", terminal.Row(5));
        terminal.Mouse(MouseAction.Wheel, 1, 1, -2);
        Assert.Contains("0", terminal.Row(1));
    }

    [Fact]
    public void Automatic_widths_come_first_and_percentages_share_the_rest()
    {
        var (button, text) = (new Button("", "") { Text = "日本", AutoWidth = true }, new Label { Text = "one\nthree", AutoWidth = true });
        var (small, large) = (new Canvas(_ => { }) { PWidth = 25 }, new Canvas(_ => { }) { PWidth = 75 });
        var stack = new StackPanel { Orientation = Orientation.Horizontal, VisibleChildren = { button, small, text, large } };
        new VisualTree { Root = stack }.Layout(29, 1);
        Assert.Equal([new Rect(0, 0, 4, 1), new Rect(4, 0, 5, 1), new Rect(9, 0, 5, 1), new Rect(14, 0, 15, 1)], stack.VisibleChildren.Select(c => c.ActualRect));
    }

    private record Item(string Name, string Detail);

    [Fact]
    public void Content_fits_into_the_width_it_asks_for()
    {
        Item[] items = [new("a", "long detail"), new("a longer name", "b")];
        TuiComponent[] contents =
        [
            new Table<Item>("", "", () => items, i => i, new("Name", 0, i => i.Name), new("", Column<Item>.Fit, i => i.Detail)),
            new BorderPanel { Title = "A title", Child = new Checkbox { Text = "ok" } },
            new ScrollPanel { VisibleChildren = { new Label { Text = "some text" }, new Markdown { Text = "- a **list**" } } },
            new TabBar("", "", "One", "Two") { ShowNumbers = true },
            new DockPanel { Left = new Label { Text = "left", AutoWidth = true }, Fill = new Button { Text = "fill" } },
        ];
        foreach (var content in contents)
        {
            var width = content.MeasureWidth(60);
            Assert.InRange(width, 5, 40);
            string[] Words(int columns) => new Terminal(content, columns, 6).Draw().Text.Split([' ', '\n', '─', '-', '+', '|'], StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(Words(60), Words(width));
        }
    }
}
