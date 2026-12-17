using Lantern.Tui.Input;
using System.Runtime.InteropServices;

namespace Lantern.Tui.Platform;

internal static class WindowsConsole
{
    private const int StdInputHandle = -10;
    private const int StdOutputHandle = -11;
    private const uint EnableProcessedOutput = 0x1;
    private const uint EnableVirtualTerminalProcessing = 0x4;

    public static nint Input => GetStdHandle(StdInputHandle);
    private static nint Output => GetStdHandle(StdOutputHandle);

    public static uint? EnableAnsi()
    {
        if (!OperatingSystem.IsWindows() || !GetConsoleMode(Output, out var mode)) return null;
        return SetConsoleMode(Output, mode | EnableProcessedOutput | EnableVirtualTerminalProcessing) ? mode : null;
    }

    public static void RestoreOutput(uint mode) => SetConsoleMode(Output, mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GetStdHandle(int handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetConsoleMode(nint handle, out uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetConsoleMode(nint handle, uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetNumberOfConsoleInputEvents(nint handle, out uint count);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool ReadConsoleInputW(nint handle, [Out] ConsoleInputRecord[] records, uint length, out uint read);
}
