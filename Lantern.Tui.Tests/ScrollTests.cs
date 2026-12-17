namespace Lantern.Tui.Tests;

public class ScrollTests
{
    private static Markdown Block(string text) => new() { Text = text };
    private static string Lines(int from, int count) => "```\n" + string.Join('\n', Enumerable.Range(from, count)) + "\n```";

    [Fact]
    public void FollowNewContentPanel_follows_until_the_user_scrolls_up()
    {
        var last = Block(Lines(10, 5));
        var panel = new FollowNewContentPanel { VisibleChildren = { Block(Lines(0, 10)), last } };
        var terminal = new Terminal(panel, 10, 4).Draw();
        Assert.Equal(" 14", terminal.Row(3)[..3]);

        last.Append("\n\nmore");
        Assert.Equal("more", terminal.Draw().Row(3).Split(' ')[0]);

        terminal.Mouse(MouseAction.Wheel, 1, 1, -3);
        var before = terminal.Row(0);
        last.Append("\n\nand more");
        Assert.Equal(before, terminal.Draw().Row(0));
        Assert.Equal(5, panel.RowsBelow);

        panel.ScrollToEnd();
        Assert.StartsWith("and more", terminal.Draw().Row(3));
        Assert.Equal(0, panel.RowsBelow);
    }

    [Fact]
    public void FollowNewContentPanel_follows_when_the_window_gets_smaller()
    {
        var panel = new FollowNewContentPanel { VisibleChildren = { Block("1\n2\n3\n4\n5\n6") } };
        new Terminal(panel, 10, 4).Draw();
        panel.Layout(new Rect(0, 0, 10, 2));
        Assert.Equal(0, panel.RowsBelow);
        panel.ScrollBy(-1);
        panel.Layout(new Rect(0, 0, 10, 2));
        Assert.Equal(1, panel.RowsBelow);
    }

    [Fact]
    public void ScrollPanel_stays_where_it_is_until_asked()
    {
        var panel = new ScrollPanel { VisibleChildren = { Block("1\n2\n3\n4") } };
        var terminal = new Terminal(panel, 10, 2).Draw();
        panel.ScrollToEnd();
        Assert.StartsWith("4", terminal.Draw().Row(1));
        panel.VisibleChildren.Add(Block("5"));
        Assert.StartsWith("4", terminal.Draw().Row(1));
        Assert.Equal(1, panel.RowsBelow);

        panel.VisibleChildren.Add(Block("6"));
        panel.ScrollToEnd();
        Assert.StartsWith("6", terminal.Draw().Row(1));
    }

    [Fact]
    public void A_child_can_grow_without_moving_away()
    {
        var first = Block("a");
        var panel = new FollowNewContentPanel { VisibleChildren = { first, Block("z") } };
        var terminal = new Terminal(panel, 10, 4).Draw();
        panel.StayHere();
        first.Text = "a\nb\nc\nd\ne";
        Assert.StartsWith("a", terminal.Draw().Row(0));
        first.Text = "a";
        terminal.Draw();
        first.Text = "a\nb\nc\nd\ne";
        Assert.StartsWith("z", terminal.Draw().Row(3));
    }

    [Fact]
    public void Shows_the_part_of_a_child_that_fits()
    {
        var panel = new ScrollPanel { Spacing = 1, ShowScrollBar = false, VisibleChildren = { Block("a\nb\nc"), Block("d\ne") } };
        var terminal = new Terminal(panel, 10, 3).Draw();
        Assert.Equal("a\nb\nc", terminal.Text);
        panel.ScrollBy(2);
        Assert.Equal("c\n\nd", terminal.Draw().Text);
        panel.ScrollPage(1);
        Assert.Equal("\nd\ne", terminal.Draw().Text);
        Assert.Equal(6, panel.MeasureHeight(10));
    }

    [Fact]
    public void The_scroll_bar_can_be_dragged()
    {
        var panel = new ScrollPanel { VisibleChildren = { Block(Lines(0, 100)) } };
        var terminal = new Terminal(panel, 10, 10).Draw();
        Assert.Equal("┃", terminal[9, 0].Text);
        terminal.Mouse(MouseAction.Press, 9, 0);
        terminal.Mouse(MouseAction.Drag, 30, 50);
        Assert.Equal(0, panel.RowsBelow);
        Assert.Equal("┃", terminal[9, 9].Text);
        terminal.Mouse(MouseAction.Drag, 9, 0);
        Assert.Equal(" 0", terminal.Row(0)[..2]);
        terminal.Mouse(MouseAction.Release, 9, 0);
        terminal.Mouse(MouseAction.Drag, 9, 9);
        Assert.Equal(" 0", terminal.Row(0)[..2]);
    }

    [Fact]
    public void Keys_scroll()
    {
        var panel = new ScrollPanel { VisibleChildren = { Block(Lines(0, 30)) } };
        var terminal = new Terminal(panel, 10, 5).Draw();
        terminal.Tree.FocusFirst();
        terminal.Press(ConsoleKey.DownArrow);
        Assert.Equal(" 1", terminal.Row(0)[..2]);
        terminal.Press(ConsoleKey.PageDown);
        Assert.Equal(" 4", terminal.Row(0)[..2]);
        terminal.Press(ConsoleKey.End);
        Assert.Equal(" 29", terminal.Row(4)[..3]);
        terminal.Press(ConsoleKey.Home);
        Assert.Equal(" 0", terminal.Row(0)[..2]);
    }
}
