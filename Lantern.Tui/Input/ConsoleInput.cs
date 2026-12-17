using Lantern.Tui.Eventing;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Lantern.Tui.Input;

internal abstract class ConsoleInput : IEventSource
{
    public const int RowsPerWheelStep = 3;
    protected const int BatchSize = 128;
    private static readonly TimeSpan PasteGap = TimeSpan.FromMilliseconds(25);
    private readonly Queue<EventBase> _batch = new();
    private long _lastCharacter;

    public static ConsoleInput Create() => OperatingSystem.IsWindows() ? new WindowsInput() : new UnixInput();

    public int Limit => 1000;

    public abstract void Begin();
    public abstract void End();

    public abstract bool UseMouse(bool on);

    protected abstract IEnumerable<EventBase> ReadBatch();

    public bool TryRead([NotNullWhen(true)] out EventBase? next)
    {
        if (_batch.Count == 0) foreach (var e in ReadBatch()) _batch.Enqueue(e);
        if (!_batch.TryDequeue(out next)) return false;
        if (next is KeyEvent key) key.Pasted = IsPasted(key.Key);
        return true;
    }

    private bool IsPasted(ConsoleKeyInfo key)
    {
        var moreFollows = _batch.TryPeek(out var following) && following is KeyEvent;
        var pasted = moreFollows || (_lastCharacter != 0 && Stopwatch.GetElapsedTime(_lastCharacter) < PasteGap);
        if (!char.IsControl(key.KeyChar) || key.Key is ConsoleKey.Enter or ConsoleKey.UpArrow or ConsoleKey.DownArrow) _lastCharacter = Stopwatch.GetTimestamp();
        return pasted;
    }
}
