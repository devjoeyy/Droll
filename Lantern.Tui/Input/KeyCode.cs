using System.Globalization;

namespace Lantern.Tui.Input;

internal static class KeyCode
{
    public const int NoModifiers = 1;
    private const int ShiftBit = 1;
    private const int AltBit = 2;
    private const int ControlBit = 4;

    public static ConsoleKeyInfo? ToKey(int code, int modifiers)
    {
        if (code > char.MaxValue) return null;
        var character = (char)code;
        if (char.IsSurrogate(character) || IsPrivate(character)) return null;

        var pressed = modifiers - NoModifiers;
        var shift = (pressed & ShiftBit) != 0;
        var alt = (pressed & AltBit) != 0;
        var control = (pressed & ControlBit) != 0;
        return new ConsoleKeyInfo(Typed(character, shift, control), KeyFor(character), shift, alt, control);
    }

    private static bool IsPrivate(char character) => char.GetUnicodeCategory(character) == UnicodeCategory.PrivateUse;

    private static char Typed(char character, bool shift, bool control)
    {
        if (control && char.IsAsciiLetter(character)) return (char)(char.ToUpperInvariant(character) - 'A' + 1);
        return shift ? char.ToUpperInvariant(character) : character;
    }

    private static ConsoleKey KeyFor(char character) => character switch
    {
        '\b' or '\u007f' => ConsoleKey.Backspace,
        '\t' => ConsoleKey.Tab,
        '\r' => ConsoleKey.Enter,
        '\u001b' => ConsoleKey.Escape,
        ' ' => ConsoleKey.Spacebar,
        _ when char.IsAsciiLetterOrDigit(character) => (ConsoleKey)char.ToUpperInvariant(character),
        _ => ConsoleKey.None,
    };
}
