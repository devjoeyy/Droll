using Lantern.Tui.Eventing;

namespace Lantern.Tui.Input;

internal class MouseRecords
{
    private const uint Moved = 1, Wheeled = 4, WheeledSideways = 8;
    private const int WheelStep = 120;
    private static readonly (uint Bit, MouseButton Button)[] Buttons = [(1, MouseButton.Left), (2, MouseButton.Right), (4, MouseButton.Middle)];
    private uint _down;
    private int _wheel;

    public MouseEvent? Read(ConsoleInputRecord record, int windowLeft, int windowTop)
    {
        var (action, button, wheel) = (MouseAction.Wheel, MouseButton.None, 0);
        if ((record.MouseFlags & Wheeled) != 0)
        {
            _wheel += (short)(record.Buttons >> 16);
            wheel = -(_wheel / WheelStep) * ConsoleInput.RowsPerWheelStep;
            _wheel %= WheelStep;
            if (wheel == 0) return null;
        }
        else if ((record.MouseFlags & WheeledSideways) != 0) return null;
        else if ((record.MouseFlags & Moved) != 0)
        {
            button = Buttons.FirstOrDefault(b => (_down & b.Bit) != 0).Button;
            action = button == MouseButton.None ? MouseAction.Move : MouseAction.Drag;
        }
        else
        {
            var before = _down;
            _down = record.Buttons & 7;
            var changed = Buttons.FirstOrDefault(b => ((before ^ _down) & b.Bit) != 0);
            if (changed.Button == MouseButton.None) return null;
            (action, button) = ((_down & changed.Bit) != 0 ? MouseAction.Press : MouseAction.Release, changed.Button);
        }
        return new MouseEvent
        {
            Action = action, Button = button, Wheel = wheel, Modifiers = record.Modifiers(record.MouseKeyState),
            ScreenX = record.MouseX - windowLeft, ScreenY = record.MouseY - windowTop,
        };
    }
}
