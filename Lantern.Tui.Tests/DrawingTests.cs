namespace Lantern.Tui.Tests;

public class DrawingTests
{
    [Fact]
    public void Components_draw_with_the_names_of_their_style()
    {
        const string Style = "name:fg-#000001 name:bg-#000002 row:bg-#000003 row:fg-#000004 picked:fg-#000005 gauge:fg-#000006 gauge:bg-#000007";
        var canvas = new Canvas(surface =>
        {
            surface.DrawText(0, 0, "a", "name");
            surface.DrawText(1, 0, "b", "picked name");
            surface.DrawLine(0, 1, new TextLine([new TextSpan("a", "name"), new TextSpan("b"), new TextSpan("c", Color.Parse("#000008"))]) { Specifier = "row" });
            surface.DrawGauge(0, 2, 4, 0.5);
        }, Style);
        var terminal = new Terminal(canvas, 10, 4).Draw();
        void Check(int x, int y, int foreground, int background)
        {
            Assert.Contains($"38;2;0;0;{foreground}", terminal[x, y].Style);
            Assert.Contains($"48;2;0;0;{background}", terminal[x, y].Style);
        }
        Check(0, 0, 1, 2);
        Check(1, 0, 5, 2);
        Check(0, 1, 1, 2);
        Check(1, 1, 4, 3);
        Check(2, 1, 8, 3);
        Assert.Contains("48;2;0;0;3", terminal[9, 1].Style);
        Check(1, 2, 6, 7);
        Check(3, 2, 6, 7);

        canvas.Style = DrawStyle.Parse("name:fg-#000009");
        Assert.Contains("38;2;0;0;9", terminal.Draw()[0, 0].Style);
    }

    [Fact]
    public void Only_changes_are_sent()
    {
        var label = new Label("", "") { Text = "count 1" };
        var terminal = new Terminal(label).Draw();
        Assert.Equal("count 1", terminal.Text);
        terminal.Draw();
        Assert.Equal(0, terminal.Sent);
        label.Text = "count 2";
        terminal.Draw();
        Assert.Equal("count 2", terminal.Text);
        Assert.True(terminal.Sent < 120, $"{terminal.Sent} characters for one digit");
    }

    [Fact]
    public void Changed_screens_look_like_new_ones()
    {
        var random = new Random(4);
        string[] words = ["abc", "日本語", "🎄", "é", "a\u0301", "✅ ok", "▓▓", "  ", "x"];
        Action<IDrawSurface> draw = _ => { };
        var changing = new Terminal(new Canvas(s => draw(s)));
        for (var frame = 0; frame < 300; frame++)
        {
            var strokes = Enumerable.Range(0, random.Next(1, 25)).Select(_ => (X: random.Next(-4, 42), Y: random.Next(-1, 11), Text: words[random.Next(words.Length)], Color: Color.FromRGB((byte)random.Next(3), 0, 0),
                Weight: (TextWeight)(random.Next(2) * (int)TextWeight.Bold), Background: random.Next(3) == 0 ? Color.FromRGB(0, 0, 9) : (Color?)null, Fill: random.Next(6) == 0)).ToArray();
            draw = surface =>
            {
                foreach (var s in strokes)
                    if (s.Fill) surface.Fill(s.X, s.Y, 7, 3, s.Color);
                    else surface.DrawText(s.X, s.Y, s.Text, s.Color, s.Weight, s.Background);
            };
            Assert.Equal(new Terminal(new Canvas(draw)).Draw().Cells, changing.Draw().Cells);
        }
    }

    [Fact]
    public void Text_cannot_control_the_terminal()
    {
        var terminal = new Terminal(new Canvas(s => s.DrawText(0, 0, "a\u001b[2Jb\u202Ec"))).Draw();
        Assert.Equal("a [2Jb\uFFFDc", terminal.Text);
    }

    [Fact]
    public void Children_take_over_colors()
    {
        var child = new Label("", "") { Text = "x" };
        var terminal = new Terminal(new BorderPanel("", "bg-#010203 fg-#040506") { Child = child }).Draw();
        Assert.Contains("48;2;1;2;3", terminal[1, 1].Style);
        Assert.Contains("38;2;4;5;6", terminal[1, 1].Style);
        child.Style = DrawStyle.Parse("bg-#070809");
        Assert.Contains("48;2;7;8;9", terminal.Draw()[1, 1].Style);
        child.Style = DrawStyle.Parse("bg-#070809 bg-nofill");
        terminal.Draw();
        Assert.Contains("48;2;7;8;9", terminal[1, 1].Style);
        Assert.Contains("48;2;1;2;3", terminal[2, 1].Style);
    }

    [Fact]
    public void Nothing_is_drawn_outside_of_the_component()
    {
        var wide = new Canvas(s =>
        {
            for (var y = -2; y < 9; y++) s.DrawText(-3, y, new string('#', 30));
        });
        var terminal = new Terminal(new Placing(wide, p => p.Layout(new Rect(2, 1, 5, 2)))).Draw();
        Assert.Equal("\n  #####\n  #####", terminal.Text);
    }

    [Fact]
    public void Text_box_counts_cells()
    {
        var box = new TextBox("box", "");
        var terminal = new Terminal(box, 6, 4);
        terminal.Draw();
        terminal.Tree.FocusFirst();
        foreach (var c in "a日本🎄b") terminal.Press(0, c);
        Assert.Equal("a日本\n🎄b", terminal.Text);
        Assert.Equal((3, 1), terminal.Cursor);
        Assert.True(terminal.CursorVisible);

        terminal.Press(ConsoleKey.LeftArrow);
        terminal.Press(ConsoleKey.Backspace);
        Assert.Equal("a日本b", box.Text);

        terminal.Click(3, 0);
        terminal.Press(ConsoleKey.Delete);
        Assert.Equal("a日b", box.Text);
        terminal.Click(5, 3);
        terminal.Press(ConsoleKey.Backspace);
        Assert.Equal("a日", box.Text);
    }

    [Fact]
    public void Text_box_grows_and_scrolls()
    {
        var box = new TextBox("box", "") { Text = "1\n2\n3\n4\n5" };
        Assert.Equal(5, box.MeasureHeight(10));
        Assert.Equal(2, new TextBox("", "") { Text = "0123456789" }.MeasureHeight(10));
        var terminal = new Terminal(box, 10, 3).Draw();
        Assert.Equal("3\n4\n5", terminal.Text);
        terminal.Mouse(MouseAction.Wheel, 0, 0, -3);
        Assert.Equal("1\n2\n3", terminal.Text);
        terminal.Tree.FocusFirst();
        terminal.Press(ConsoleKey.UpArrow);
        Assert.Contains("4", terminal.Text);
    }

    [Fact]
    public void Options_wrap_and_stay_visible()
    {
        var list = new OptionsList("list", "selected:bg-#000009") { Options = [.. Enumerable.Range(1, 9).Select(i => OptionsList.Option.Create($"option {i}", i))], SelectedIndex = 0 };
        var terminal = new Terminal(list, 20, 3).Draw();
        terminal.Tree.FocusFirst();
        for (var i = 0; i < 4; i++) terminal.Press(ConsoleKey.DownArrow);
        Assert.Equal("option 3\noption 4\noption 5", terminal.Text);
        Assert.Contains("48;2;0;0;9", terminal[19, 2].Style);

        var submitted = "";
        list.OnSubmitted = o => submitted = o.Text;
        terminal.Click(1, 0);
        Assert.Equal((2, ""), (list.SelectedIndex, submitted));
        terminal.Click(1, 0);
        Assert.Equal("option 3", submitted);
        terminal.Mouse(MouseAction.Wheel, 1, 0, 3);
        Assert.Equal("option 6", terminal.Row(0));
    }
}
