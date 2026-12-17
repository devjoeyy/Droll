using Lantern.Tui.Eventing;
using System.Diagnostics;

namespace Lantern.Tui.Input;

internal class UnixInput : ConsoleInput
{
    private readonly TerminalSequences _sequences = new();
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(40);
    private bool _mouse;
    private long _lastKey;

    public override void Begin() { }
    public override void End() => UseMouse(false);

    public override bool UseMouse(bool on)
    {
        var terminal = Environment.GetEnvironmentVariable("TERM");
        var hasMouse = !string.IsNullOrEmpty(terminal) && terminal is not ("dumb" or "linux");
        if (!hasMouse || Console.IsOutputRedirected) on = false;
        if (on != _mouse)
        {
            Console.Out.Write(on ? Ansi.MouseOn : Ansi.MouseOff);
            Console.Out.Flush();
        }
        return _mouse = on;
    }

    protected override IEnumerable<EventBase> ReadBatch()
    {
        var events = new List<EventBase>();
        while (events.Count < BatchSize && Console.KeyAvailable)
        {
            events.AddRange(_sequences.Add(Console.ReadKey(true)));
            _lastKey = Stopwatch.GetTimestamp();
        }
        if (Stopwatch.GetElapsedTime(_lastKey) > Patience) events.AddRange(_sequences.Flush());
        return events;
    }
}
