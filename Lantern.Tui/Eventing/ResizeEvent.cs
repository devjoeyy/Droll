namespace Lantern.Tui.Eventing;

public class ResizeEvent(int width, int height) : EventBase
{
    public int Width => width;
    public int Height => height;

    public override bool Replaces(EventBase previous) => previous is ResizeEvent;
}
