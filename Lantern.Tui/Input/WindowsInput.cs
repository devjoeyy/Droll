using Lantern.Tui.Eventing;
using Lantern.Tui.Platform;

namespace Lantern.Tui.Input;

internal class WindowsInput : ConsoleInput
{
    private const uint EnableMouseInput = 0x10;
    private const uint EnableQuickEdit = 0x40;
    private const uint EnableExtendedFlags = 0x80;
    private const uint EnableVirtualTerminalInput = 0x200;
    private const uint Changed = EnableMouseInput | EnableQuickEdit | EnableExtendedFlags | EnableVirtualTerminalInput;

    private readonly ConsoleInputRecord[] _records = new ConsoleInputRecord[BatchSize];
    private readonly MouseRecords _mouse = new();
    private nint _handle;
    private uint? _previousMode;

    public override void Begin()
    {
        _handle = WindowsConsole.Input;
        if (!WindowsConsole.GetConsoleMode(_handle, out var mode)) return;
        _previousMode = mode;
        WindowsConsole.SetConsoleMode(_handle, mode & ~EnableVirtualTerminalInput);
    }

    public override void End()
    {
        if (_previousMode != null && WindowsConsole.GetConsoleMode(_handle, out var mode))
            WindowsConsole.SetConsoleMode(_handle, (mode & ~Changed) | (_previousMode.Value & Changed) | EnableExtendedFlags);
        _previousMode = null;
    }

    public override bool UseMouse(bool on)
    {
        if (!WindowsConsole.GetConsoleMode(_handle, out var mode)) return false;
        mode = on ? (mode | EnableMouseInput) & ~EnableQuickEdit : (mode & ~EnableMouseInput) | (_previousMode.GetValueOrDefault() & EnableQuickEdit);
        return WindowsConsole.SetConsoleMode(_handle, mode | EnableExtendedFlags) && on;
    }

    protected override IEnumerable<EventBase> ReadBatch()
    {
        var events = new List<EventBase>();
        while (events.Count == 0 && WindowsConsole.GetNumberOfConsoleInputEvents(_handle, out var waiting) && waiting > 0)
        {
            if (!WindowsConsole.ReadConsoleInputW(_handle, _records, (uint)_records.Length, out var count)) break;
            foreach (var record in _records.AsSpan(0, (int)count))
            {
                if (record.EventType == ConsoleInputRecord.Key) AddKey(events, record);
                else if (record.EventType == ConsoleInputRecord.Mouse) AddMouse(events, record);
            }
        }
        return events;
    }

    private static void AddKey(List<EventBase> events, ConsoleInputRecord record)
    {
        var key = ToKey(record);
        if (key == null) return;
        for (var i = 0; i < Math.Max((ushort)1, record.RepeatCount); i++) events.Add(new KeyEvent(key.Value));
    }

    private void AddMouse(List<EventBase> events, ConsoleInputRecord record)
    {
        var mouse = _mouse.Read(record, Console.WindowLeft, Console.WindowTop);
        if (mouse != null) events.Add(mouse);
    }

    internal static ConsoleKeyInfo? ToKey(ConsoleInputRecord record)
    {
        const ushort Shift = 0x10, Control = 0x11, Alt = 0x12, CapsLock = 0x14, NumLock = 0x90, ScrollLock = 0x91;
        var code = record.KeyCode;
        var character = (char)record.Character;
        if (record.KeyDown == 0)
        {
            if (code != Alt || character == 0) return null;
        }
        else
        {
            if (code is Shift or Control or Alt or CapsLock or NumLock or ScrollLock) return null;
            var alt = (record.KeyState & (ConsoleInputRecord.LeftAlt | ConsoleInputRecord.RightAlt)) != 0;
            var extended = (record.KeyState & ConsoleInputRecord.Extended) != 0;
            var digit = code is >= 0x60 and <= 0x69;
            var digitWithoutNumLock = !extended && code is 0x0C or (>= 0x21 and <= 0x28) or 0x2D;
            if (alt && character == 0 && (digit || digitWithoutNumLock)) return null;
        }
        var modifiers = record.Modifiers(record.KeyState);
        return new ConsoleKeyInfo(character, (ConsoleKey)code, modifiers.HasFlag(ConsoleModifiers.Shift), modifiers.HasFlag(ConsoleModifiers.Alt), modifiers.HasFlag(ConsoleModifiers.Control));
    }
}
