namespace Lantern.Tui.Eventing;

public enum MouseAction { Press, Release, Drag, Wheel, Move }
public enum MouseButton { None, Left, Middle, Right }

public class MouseEvent : EventBase
{
    public MouseAction Action { get; init; }
    public MouseButton Button { get; init; }
    public int ScreenX { get; init; }
    public int ScreenY { get; init; }
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int Wheel { get; init; }
    public int Clicks { get; internal set; } = 1;
    public bool Dragged { get; internal set; }
    public ConsoleModifiers Modifiers { get; init; }

    public bool IsClick => Action == MouseAction.Press && Button == MouseButton.Left;

    public override bool Replaces(EventBase previous)
    {
        var onlyMoves = Action is MouseAction.Move or MouseAction.Drag;
        return onlyMoves && previous is MouseEvent mouse && mouse.Action == Action && mouse.Button == Button;
    }
}
