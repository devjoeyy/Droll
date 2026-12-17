using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Lantern.Tui.Eventing;

internal class PostedActions : IEventSource
{
    private readonly ConcurrentQueue<Action> _waiting = new();

    public int Limit => 1000;

    public void Add(Action action) => _waiting.Enqueue(action);

    public bool TryRead([NotNullWhen(true)] out EventBase? next)
    {
        next = _waiting.TryDequeue(out var action) ? new PostedAction(action) : null;
        return next != null;
    }

    public void End() => _waiting.Clear();
}
