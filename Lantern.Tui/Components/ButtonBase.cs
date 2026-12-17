using Lantern.Tui.Eventing;

namespace Lantern.Tui.Components;

public abstract class ButtonBase : TextComponent
{
    protected ButtonBase() { }
    protected ButtonBase(string id, string style) : base(id, style) { }

    public override bool CanFocus => true;
    protected abstract void Press();

    public override void OnFocusedKeyPressed(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key is not (ConsoleKey.Enter or ConsoleKey.Spacebar)) return;
        keyEvent.Handled = true;
        Press();
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        if (!mouseEvent.IsClick) return;
        mouseEvent.Handled = true;
        Press();
    }
}
