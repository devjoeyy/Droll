namespace Lantern.Tui.Eventing;

public class KeyEvent(ConsoleKeyInfo key) : EventBase
{
    public ConsoleKeyInfo Key => key;
    public bool Pasted { get; set; }
}
