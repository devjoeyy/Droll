namespace Lantern.Tui.Tests;

public class FocusTests
{
    private class Probe(string name, List<string> log, params TuiComponent[] children) : TuiComponent(name, "")
    {
        public string Handles { get; set; } = "";
        public bool Wants { get; set; } = true;
        public override bool CanFocus => Wants;
        public override List<TuiComponent> VisibleChildren { get; } = [.. children];
        private void Note(string what, KeyEvent e)
        {
            log.Add($"{Id} {what}");
            e.Handled = Handles == what;
        }
        public override void OnKeyPreview(KeyEvent e) => Note("preview", e);
        public override void OnFocusedKeyPressed(KeyEvent e) => Note("focused", e);
        public override void OnKeyPressed(KeyEvent e) => Note("pressed", e);
    }

    [Fact]
    public void Keys_go_to_the_focus_and_back()
    {
        var log = new List<string>();
        var (inner, other) = (new Probe("inner", log), new Probe("other", log));
        var root = new Probe("root", log, new Probe("outer", log, inner) { Wants = false }, other) { Wants = false };
        var terminal = new Terminal(root).Focus(inner).Draw();
        Assert.False(terminal.Press(ConsoleKey.A, 'a').Handled);
        Assert.Equal(["root preview", "outer preview", "inner preview", "inner focused", "inner pressed", "outer pressed", "root pressed"], log);

        log.Clear();
        inner.Handles = "focused";
        Assert.True(terminal.Press(ConsoleKey.A, 'a').Handled);
        Assert.Equal("inner focused", log[^1]);

        log.Clear();
        root.Handles = "preview";
        terminal.Press(ConsoleKey.A, 'a');
        Assert.Equal(["root preview"], log);
    }

    [Fact]
    public void Without_a_focus_everything_visible_gets_keys()
    {
        var log = new List<string>();
        var root = new Probe("root", log, new Probe("a", log) { Wants = false }, new Probe("b", log) { Wants = false }) { Wants = false };
        new Terminal(root).Focus().Draw().Press(ConsoleKey.A, 'a');
        Assert.Equal(["root preview", "a preview", "b preview", "b pressed", "a pressed", "root pressed"], log);
    }

    [Fact]
    public void The_focus_comes_back_when_something_closes()
    {
        var (first, second, dialog) = (new TextBox("first", ""), new TextBox("second", ""), new TextBox("dialog", ""));
        var page = new StackPanel { VisibleChildren = { first, second } };
        var switcher = new SwitchPanel { Children = { page, dialog } };
        var terminal = new Terminal(switcher).Focus(second).Draw();

        switcher.Switch(dialog.Id);
        terminal.Press(ConsoleKey.A, 'a');
        Assert.Equal(("a", ""), (dialog.Text, second.Text));
        Assert.Equal(dialog, terminal.Tree.Focused);
        Assert.False(second.Focused);

        switcher.Switch(page.Id);
        terminal.Press(ConsoleKey.B, 'b');
        Assert.Equal(("a", "", "b"), (dialog.Text, first.Text, second.Text));
        Assert.True(terminal.CursorVisible);
    }

    [Fact]
    public void Some_things_are_clicked_without_taking_the_focus()
    {
        var pressed = 0;
        var (box, button) = (new TextBox("", "") { PHeight = 50 }, new Button("", "") { Text = "ok", MouseOnly = true, PHeight = 50, Command = () => pressed++ });
        var terminal = new Terminal(new StackPanel { VisibleChildren = { button, box } }).Focus().Draw();
        Assert.True(box.Focused);
        terminal.Click(0, 0);
        Assert.Equal((1, true), (pressed, box.Focused));
        terminal.Press(ConsoleKey.Tab, '\t');
        Assert.True(box.Focused);
        Assert.False(terminal.Tree.Focus(button));
    }

    [Fact]
    public void Disabled_components_keep_the_focus_but_get_no_keys()
    {
        var (box, root) = (new TextBox("", ""), new List<string>());
        var terminal = new Terminal(new Probe("root", root, box) { Wants = false }).Focus().Draw();
        box.Disabled = true;
        terminal.Press(ConsoleKey.A, 'a');
        Assert.Equal(("", true), (box.Text, box.Focused));
        Assert.Contains("root pressed", root);
    }

    [Fact]
    public void Nothing_inside_of_a_disabled_panel_works()
    {
        var pressed = 0;
        var button = new Button("", "disabled:fg-#000001") { Text = "ok", Command = () => pressed++ };
        var panel = new BorderPanel { Child = button, Disabled = true };
        var terminal = new Terminal(panel).Focus().Draw();
        Assert.False(button.Focused);
        Assert.False(terminal.Click(1, 1).Handled);
        Assert.False(terminal.Tree.Focus(button));
        Assert.Equal(0, pressed);
        Assert.Contains("38;2;0;0;1", terminal[1, 1].Style);

        panel.Disabled = false;
        terminal.Draw().Click(1, 1);
        Assert.Equal((1, true), (pressed, button.Focused));
        panel.Disabled = true;
        Assert.False(terminal.Press(ConsoleKey.Enter).Handled);
        Assert.Equal(1, pressed);
    }

    [Fact]
    public void The_editor_of_a_form_has_the_focus_until_it_closes()
    {
        var name = "a";
        FormField[] fields = [FormField.Text("Name", "help", () => name, v => name = v)];
        var (form, box) = (new Form("form", "", () => fields, _ => { }), new TextBox("", ""));
        var terminal = new Terminal(new StackPanel { VisibleChildren = { form, box } }).Focus().Draw();
        Assert.Equal(form, terminal.Tree.Focused);
        terminal.Press(ConsoleKey.Enter);
        Assert.Equal(form, terminal.Tree.Focused!.Parent);
        terminal.Press(ConsoleKey.B, 'b');
        terminal.Press(ConsoleKey.Escape);
        Assert.Equal((form, "a"), (terminal.Tree.Focused, name));

        terminal.Press(ConsoleKey.Enter);
        terminal.Press(ConsoleKey.C, 'c');
        terminal.Click(0, 9);
        Assert.Equal((box, "a"), (terminal.Tree.Focused, name));
        Assert.Empty(form.VisibleChildren);
    }

    [Fact]
    public void Pasted_line_breaks_do_not_submit()
    {
        var submitted = 0;
        var box = new TextBox("", "") { OnSubmitted = _ => submitted++ };
        var terminal = new Terminal(box).Focus().Draw();
        terminal.Press(ConsoleKey.A, 'a');
        terminal.Press(ConsoleKey.Enter, '\r', pasted: true);
        Assert.Equal(("a\n", 0), (box.Text, submitted));
        terminal.Press(ConsoleKey.Enter, '\r');
        var singleLine = new SingleLineTextBox { OnSubmitted = _ => submitted++ };
        new Terminal(singleLine).Focus().Draw().Press(ConsoleKey.Enter, '\r', pasted: true);
        Assert.Equal(2, submitted);
    }
}
