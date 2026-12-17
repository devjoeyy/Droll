namespace Lantern.Tui.Tests;

public class PopupTests
{
    private static Dialog Ask(Action yes)
    {
        var dialog = new Dialog("Sure?", "border-single bg-#000009") { Child = new Label { Text = "It is gone then." }, PWidth = 100 };
        dialog.AddButton("No");
        dialog.AddButton("Yes", yes);
        return dialog;
    }

    [Fact]
    public void A_dialog_is_in_the_middle_and_over_everything()
    {
        var page = new Canvas(s => { for (var y = 0; y < s.Height; y++) s.DrawText(0, y, new string('#', s.Width)); });
        var terminal = new Terminal(page, 24, 9).Draw();
        var dialog = Ask(() => { });
        dialog.PWidth = 84;
        terminal.Tree.Show(dialog);
        terminal.Draw();
        Assert.Equal("""
            ########################
            ########################
            ##┌─ Sure? ──────────┐##
            ##│ It is gone then. │##
            ##│                  │##
            ##│       No    Yes  │##
            ##└──────────────────┘##
            ########################
            ########################
            """.ReplaceLineEndings("\n"), terminal.Text);
        Assert.Contains("48;2;0;0;9", terminal[4, 4].Style);
        dialog.Close();
        Assert.DoesNotContain("Sure", terminal.Draw().Text);
    }

    [Fact]
    public void Nothing_behind_a_dialog_can_be_used()
    {
        var pressed = 0;
        var root = new Keys();
        var (box, button) = (new TextBox("box", ""), new Button("", "") { Text = "press", Command = () => pressed++ });
        root.VisibleChildren.AddRange([button, box]);
        var terminal = new Terminal(root, 24, 20).Focus(box).Draw();
        var answer = "";
        var dialog = Ask(() => answer = "yes");
        terminal.Tree.Show(dialog);

        terminal.Press(ConsoleKey.A, 'a');
        Assert.Equal(("", 0), (box.Text, root.Pressed));
        terminal.Click(1, 0);
        Assert.Equal((0, true), (pressed, dialog.IsOpen));
        Assert.False(terminal.Tree.Focus(box));
        Assert.Empty(terminal.Tree.HitTest(0, 0));
        for (var i = 0; i < 3; i++)
        {
            terminal.Press(ConsoleKey.Tab, '\t');
            Assert.True(dialog.ChildFocused);
        }
        terminal.Press(ConsoleKey.Enter);
        Assert.Equal(("yes", false), (answer, dialog.IsOpen));
        terminal.Press(ConsoleKey.B, 'b');
        Assert.Equal("b", box.Text);
    }

    [Fact]
    public void Dialogs_are_answered_with_keys_or_the_mouse()
    {
        var (yes, closed) = (0, 0);
        var terminal = new Terminal(new TextBox(), 24, 7).Focus().Draw();
        Dialog Open()
        {
            var dialog = Ask(() => yes++);
            dialog.OnClosed = () => closed++;
            terminal.Tree.Show(dialog);
            terminal.Draw();
            return dialog;
        }

        Open();
        terminal.Press(ConsoleKey.Enter);
        Assert.Equal((0, 1), (yes, closed));
        Open();
        terminal.Press(ConsoleKey.RightArrow);
        terminal.Press(ConsoleKey.Enter);
        Assert.Equal((1, 2), (yes, closed));
        Open();
        terminal.Press(ConsoleKey.Escape);
        Open();
        terminal.Press(ConsoleKey.C, '\u0003', control: true);
        Assert.Equal((1, 4), (yes, closed));
        Open();
        var x = terminal.Row(4).IndexOf("Yes", StringComparison.Ordinal);
        terminal.Click(x, 4);
        Assert.Equal((2, 5), (yes, closed));
    }

    [Fact]
    public void Dialogs_can_be_on_top_of_each_other()
    {
        var terminal = new Terminal(new TextBox(), 24, 9).Focus().Draw();
        var (first, second) = (Ask(() => { }), Ask(() => { }));
        terminal.Tree.Show(first);
        terminal.Draw();
        terminal.Tree.Show(second);
        terminal.Press(ConsoleKey.Escape);
        Assert.Equal((true, false), (first.IsOpen, second.IsOpen));
        Assert.True(first.ChildFocused);
    }

    [Fact]
    public void Popups_are_next_to_their_anchor()
    {
        var (top, bottom) = (new TextBox("top", "") { PHeight = 20 }, new TextBox("bottom", "") { PHeight = 20 });
        var page = new DockPanel { Top = top, Bottom = bottom, Fill = new Canvas(_ => { }) };
        var terminal = new Terminal(page, 20, 10).Focus(top).Draw();
        Popup Menu(TuiComponent anchor, int rows) => new(anchor) { Child = new Canvas(_ => { }) { Rows = rows } };

        var (below, above, large) = (Menu(top, 3), Menu(bottom, 3), Menu(bottom, 30));
        foreach (var popup in new[] { below, above, large }) terminal.Tree.Show(popup);
        terminal.Draw();
        Assert.Equal(new Rect(0, 2, 20, 3), below.ActualRect);
        Assert.Equal(new Rect(0, 5, 20, 3), above.ActualRect);
        Assert.Equal(new Rect(0, 0, 20, 8), large.ActualRect);
        Assert.True(top.Focused);
        (below.Above, above.Above) = (true, true);
        bottom.PHeight = 50;
        terminal.Draw();
        Assert.Equal(new Rect(0, 2, 20, 3), below.ActualRect);
        Assert.Equal(new Rect(0, 2, 20, 3), above.ActualRect);

        page.Bottom = null;
        terminal.Draw();
        Assert.Equal((true, false, false), (below.IsOpen, above.IsOpen, large.IsOpen));
    }

    [Fact]
    public void A_click_somewhere_else_closes_a_popup()
    {
        var button = new Button("", "") { Text = "menu", PHeight = 10 };
        var menu = new Popup(button);
        button.Command = () => { if (menu.IsOpen) menu.Close(); else button.Text = "open"; };
        var other = new Button("", "") { Text = "other", PHeight = 10 };
        var pressed = 0;
        other.Command = () => pressed++;
        var chosen = "";
        menu.Child = new OptionsList { Options = ["a", "b"], OnSubmitted = o => chosen = o.Text };
        var terminal = new Terminal(new DockPanel { Top = button, Bottom = other }, 20, 10).Focus(other).Draw();

        terminal.Tree.Show(menu);
        terminal.Press(ConsoleKey.DownArrow);
        terminal.Press(ConsoleKey.Enter);
        Assert.Equal(("a", true), (chosen, menu.IsOpen));
        terminal.Click(0, 1);
        Assert.True(menu.IsOpen);
        terminal.Click(0, 0);
        Assert.Equal((false, "menu"), (menu.IsOpen, button.Text));

        terminal.Tree.Show(menu);
        terminal.Draw();
        terminal.Click(0, 9);
        Assert.Equal((false, 1), (menu.IsOpen, pressed));
    }

    [Fact]
    public void Popups_can_be_as_wide_as_their_content()
    {
        var (left, right) = (new Button("", "") { Text = "go", AutoWidth = true }, new Button("", "") { Text = "go", AutoWidth = true });
        var page = new StackPanel("", "halign-content-right") { Orientation = Orientation.Horizontal, VisibleChildren = { left, new Canvas(_ => { }), right } };
        var terminal = new Terminal(page, 30, 8).Focus(left).Draw();
        Popup Menu(TuiComponent anchor) => new(anchor) { AutoWidth = true, Child = new OptionsList { Options = ["Tea", "Hot chocolate"], MouseOnly = true } };
        left.PHeight = right.PHeight = 25;
        foreach (var anchor in new[] { left, right }) terminal.Tree.Show(Menu(anchor));
        terminal.Draw();
        Assert.Equal([new Rect(0, 2, 13, 2), new Rect(17, 2, 13, 2)], terminal.Tree.Popups.Select(p => p.ActualRect));

        terminal.Tree.Popups[0].PWidth = 20;
        Assert.Equal(new Rect(0, 2, 6, 4), terminal.Draw().Tree.Popups[0].ActualRect);
    }

    [Fact]
    public void Dialogs_can_be_as_wide_as_their_content()
    {
        var terminal = new Terminal(new TextBox(), 60, 9).Focus().Draw();
        var dialog = Ask(() => { });
        dialog.AutoWidth = true;
        terminal.Tree.Show(dialog);
        terminal.Draw();
        Assert.Equal("It is gone then.".Length + 4, dialog.ActualRect.Width);
        (dialog.Child as Label)!.Text = "?";
        terminal.Draw();
        Assert.Equal(" No    Yes ".Length + 4, dialog.ActualRect.Width);
        dialog.Title = "A longer title";
        Assert.Contains("─ A longer title ─", terminal.Draw().Text);
    }

    [Fact]
    public void A_dialog_can_use_other_keys()
    {
        var terminal = new Terminal(new TextBox(), 24, 9).Focus().Draw();
        var again = 0;
        var dialog = Ask(() => { });
        dialog.OnKey = key => key.Key == ConsoleKey.C && ++again > 0;
        terminal.Tree.Show(dialog);
        Assert.True(terminal.Press(ConsoleKey.C, '\u0003', control: true).Handled);
        Assert.Equal((1, true), (again, dialog.IsOpen));
        terminal.Press(ConsoleKey.Escape);
        Assert.False(dialog.IsOpen);
    }

    private class Keys : TuiComponent
    {
        public int Pressed { get; private set; }
        public override List<TuiComponent> VisibleChildren { get; } = [];
        protected override void LayoutChildren(Rect area)
        {
            for (var i = 0; i < VisibleChildren.Count; i++) VisibleChildren[i].Layout(area with { Y = area.Y + i, Height = 1 });
        }
        public override void OnKeyPreview(KeyEvent keyEvent) => Pressed++;
    }
}
