using System.Runtime.InteropServices;

namespace Lantern.Tui.Input;

[StructLayout(LayoutKind.Explicit, Size = 20)]
internal struct ConsoleInputRecord
{
    public const ushort Key = 1, Mouse = 2;
    public const uint RightAlt = 1, LeftAlt = 2, RightControl = 4, LeftControl = 8, ShiftPressed = 0x10, Extended = 0x100;

    [FieldOffset(0)] public ushort EventType;

    [FieldOffset(4)] public int KeyDown;
    [FieldOffset(8)] public ushort RepeatCount;
    [FieldOffset(10)] public ushort KeyCode;
    [FieldOffset(14)] public ushort Character;
    [FieldOffset(16)] public uint KeyState;

    [FieldOffset(4)] public short MouseX;
    [FieldOffset(6)] public short MouseY;
    [FieldOffset(8)] public uint Buttons;
    [FieldOffset(12)] public uint MouseKeyState;
    [FieldOffset(16)] public uint MouseFlags;

    public readonly ConsoleModifiers Modifiers(uint state) =>
        ((state & ShiftPressed) != 0 ? ConsoleModifiers.Shift : 0) | ((state & (LeftAlt | RightAlt)) != 0 ? ConsoleModifiers.Alt : 0) | ((state & (LeftControl | RightControl)) != 0 ? ConsoleModifiers.Control : 0);
}
