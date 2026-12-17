using Lantern.Tui.Components;
using Lantern.Tui.Eventing;
using Lantern.Tui.Rendering;
using System.Diagnostics;

namespace Lantern.Tui.Interaction;

internal class MouseRouter(VisualTree tree, FocusManager focus, TextSelection selection)
{
    private record LastPress(Point Position, MouseButton Button, long Time, int Clicks);

    private static readonly TimeSpan DoubleClickTime = TimeSpan.FromMilliseconds(400);
    private Point? _pointerOnScreen;
    private List<TuiComponent> _hovered = [];
    private TuiComponent? _captured;
    private LastPress? _lastPress;
    private bool _draggedSincePress;

    public void Handle(MouseEvent e)
    {
        _pointerOnScreen = new Point(e.ScreenX, e.ScreenY);
        switch (e.Action)
        {
            case MouseAction.Press: Press(e); break;
            case MouseAction.Drag: Drag(e); break;
            case MouseAction.Release: Release(e); break;
            case MouseAction.Wheel: Send(e, tree.HitTest(e.ScreenX, e.ScreenY)); break;
            case MouseAction.Move: selection.EndDrag(); break;
        }
    }

    public void ForgetPointer()
    {
        _pointerOnScreen = null;
        _captured = null;
        selection.EndDrag();
        UpdateHovered();
    }

    // Before every frame, because components can move below the pointer
    public void UpdateHovered()
    {
        var isDragging = _captured != null || selection.Dragging;
        if (isDragging) return;
        foreach (var component in _hovered) component.Pointer = null;
        _hovered = [];
        if (_pointerOnScreen == null) return;
        var pointer = _pointerOnScreen.Value;
        _hovered = tree.HitTest(pointer.X, pointer.Y);
        foreach (var component in _hovered) component.Pointer = new Point(pointer.X - component.ActualRect.X, pointer.Y - component.ActualRect.Y);
    }

    private void Press(MouseEvent e)
    {
        _draggedSincePress = false;
        _captured = null;
        ClosePopupsAround(e.ScreenX, e.ScreenY);
        if (e.Button == MouseButton.Right && tree.Copy())
        {
            e.Handled = true;
            return;
        }
        tree.Deselect();
        e.Clicks = CountClicks(e);
        _lastPress = new LastPress(new Point(e.ScreenX, e.ScreenY), e.Button, Stopwatch.GetTimestamp(), e.Clicks);

        var path = tree.HitTest(e.ScreenX, e.ScreenY);
        if (e.Button is MouseButton.Left or MouseButton.Right) path.Find(focus.Focus);
        _captured = Send(e, path);
        if (_captured == null && e.IsClick) selection.Start(path, e.ScreenX, e.ScreenY, e.Clicks);
    }

    private void Drag(MouseEvent e)
    {
        _draggedSincePress |= new Point(e.ScreenX, e.ScreenY) != _lastPress?.Position;
        if (_captured != null) Send(e, _captured);
        else if (selection.Dragging) selection.DragTo(e.ScreenX, e.ScreenY);
        else Send(e, tree.HitTest(e.ScreenX, e.ScreenY));
    }

    private void Release(MouseEvent e)
    {
        e.Dragged = _draggedSincePress;
        e.Clicks = _lastPress?.Clicks ?? 0;
        if (_captured != null)
        {
            var captured = _captured;
            _captured = null;
            Send(e, captured);
            return;
        }
        if (selection.Dragging)
        {
            selection.DragTo(e.ScreenX, e.ScreenY);
            selection.EndDrag();
        }
        Send(e, tree.HitTest(e.ScreenX, e.ScreenY));
    }

    private int CountClicks(MouseEvent press)
    {
        if (_lastPress == null) return 1;
        var samePlace = new Point(press.ScreenX, press.ScreenY) == _lastPress.Position;
        var sameButton = press.Button == _lastPress.Button;
        var soonEnough = Stopwatch.GetElapsedTime(_lastPress.Time) < DoubleClickTime;
        return samePlace && sameButton && soonEnough ? _lastPress.Clicks + 1 : 1;
    }

    private void ClosePopupsAround(int x, int y)
    {
        while (tree.Popups.Count > 0 && tree.Popups[^1].ClosesWithClickAt(x, y)) tree.Popups[^1].Close();
    }

    private static TuiComponent? Send(MouseEvent e, List<TuiComponent> path)
    {
        foreach (var component in path)
        {
            if (!component.Enabled) continue;
            Send(e, component);
            if (e.Handled) return component;
        }
        return null;
    }

    private static void Send(MouseEvent e, TuiComponent component)
    {
        e.X = e.ScreenX - component.ActualRect.X;
        e.Y = e.ScreenY - component.ActualRect.Y;
        component.OnMouse(e);
    }
}
