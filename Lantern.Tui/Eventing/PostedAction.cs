namespace Lantern.Tui.Eventing;

internal class PostedAction(Action action) : EventBase
{
    public void Run() => action();
}
