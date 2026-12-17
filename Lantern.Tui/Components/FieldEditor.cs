using Lantern.Tui.Eventing;

namespace Lantern.Tui.Components;

internal class FieldEditor : SingleLineTextBox
{
    private readonly FormField _field;
    private readonly Action _onClosed;
    private readonly Action<string> _onError;

    public FieldEditor(FormField field, string style, Action onClosed, Action<string> onError) : base("", style)
    {
        _field = field;
        _onClosed = onClosed;
        _onError = onError;
        Text = field.Edit!();
    }

    public void Save()
    {
        try
        {
            _field.Save!(Text.ReplaceLineEndings("").Trim());
            _onClosed();
        }
        catch (FieldException e)
        {
            _onError(e.Message);
        }
    }

    public override void Update(int deltaTicks)
    {
        base.Update(deltaTicks);
        var userWentSomewhereElse = !Focused;
        if (userWentSomewhereElse) _onClosed();
    }

    public override void OnFocusedKeyPressed(KeyEvent keyEvent)
    {
        switch (keyEvent.Key.Key)
        {
            case ConsoleKey.Escape: _onClosed(); break;
            case ConsoleKey.Enter or ConsoleKey.Tab: Save(); break;
            case ConsoleKey.UpArrow or ConsoleKey.DownArrow: break;
            default: base.OnFocusedKeyPressed(keyEvent); return;
        }
        keyEvent.Handled = true;
    }
}
