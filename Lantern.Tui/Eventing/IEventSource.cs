using System.Diagnostics.CodeAnalysis;

namespace Lantern.Tui.Eventing;

public interface IEventSource
{
    int Limit => 256;

    // Called once before the first TryRead, to prepare what the source reads from
    void Begin() { }

    bool TryRead([NotNullWhen(true)] out EventBase? next);

    // Called once after the last TryRead, to undo what Begin did. Also when the app failed, so it must not throw.
    void End() { }
}
