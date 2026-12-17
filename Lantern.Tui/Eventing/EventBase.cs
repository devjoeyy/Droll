namespace Lantern.Tui.Eventing;

public abstract class EventBase
{
    public bool Handled { get; set; }

    public virtual bool Replaces(EventBase previous) => false;
}
