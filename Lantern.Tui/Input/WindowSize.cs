using Lantern.Tui.Eventing;
using System.Diagnostics.CodeAnalysis;

namespace Lantern.Tui.Input;

internal class WindowSize : IEventSource
{
    private int _width = -1;
    private int _height = -1;

    public bool TryRead([NotNullWhen(true)] out EventBase? next)
    {
        next = null;
        var width = Console.WindowWidth;
        var height = Console.WindowHeight;
        if (width == _width && height == _height) return false;
        _width = width;
        _height = height;
        next = new ResizeEvent(width, height);
        return true;
    }
}
