using Lantern.Tui.Components;
using Lantern.Tui.Eventing;

namespace Lantern.Tui.Interaction;

internal class KeyRouter(VisualTree tree, FocusManager focus, TextSelection selection)
{
    public void Handle(KeyEvent e)
    {
        ChangeSelection(e);
        if (!e.Handled) SendToComponents(e);
        if (!e.Handled && e.Key.Key == ConsoleKey.Tab)
        {
            focus.Move(e.Key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? -1 : 1);
            e.Handled = true;
        }
    }

    private void ChangeSelection(KeyEvent e)
    {
        var key = e.Key.Key;
        var control = e.Key.Modifiers.HasFlag(ConsoleModifiers.Control);
        var alt = e.Key.Modifiers.HasFlag(ConsoleModifiers.Alt);
        var shift = e.Key.Modifiers.HasFlag(ConsoleModifiers.Shift);
        if (key == ConsoleKey.C && control && !alt) e.Handled = tree.Copy();
        else if (!selection.Active) return;
        else if (shift && selection.OnKey(e.Key)) e.Handled = true;
        else if (key == ConsoleKey.Escape)
        {
            e.Handled = selection.Exists;
            selection.Clear();
        }
        else if (!Scrolls(key)) selection.Clear();
    }

    private static bool Scrolls(ConsoleKey key) =>
        key is ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown or ConsoleKey.Home or ConsoleKey.End;

    private void SendToComponents(KeyEvent e)
    {
        focus.Update();
        var path = focus.Focused != null ? focus.PathTo(focus.Focused)! : Everything();
        foreach (var component in path)
        {
            if (component.Enabled) component.OnKeyPreview(e);
            if (e.Handled) return;
        }
        var focused = focus.Focused;
        if (focused != null && focused.Enabled) focused.OnFocusedKeyPressed(e);
        if (e.Handled) return;
        foreach (var component in path.AsEnumerable().Reverse())
        {
            if (component.Enabled) component.OnKeyPressed(e);
            if (e.Handled) return;
        }
    }

    private List<TuiComponent> Everything()
    {
        var all = new List<TuiComponent>();
        focus.ActivePopupOrRoot?.Visit(all.Add);
        return all;
    }
}
