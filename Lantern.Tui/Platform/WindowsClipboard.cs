using System.Runtime.InteropServices;

namespace Lantern.Tui.Platform;

internal static class WindowsClipboard
{
    private const uint UnicodeText = 13;
    private const uint Moveable = 2;

    public static bool TrySet(string text)
    {
        var characters = (text.ReplaceLineEndings("\r\n") + '\0').ToCharArray();
        if (!TryOpen()) return false;
        try
        {
            var memory = GlobalAlloc(Moveable, (nuint)(characters.Length * sizeof(char)));
            if (memory == 0) return false;
            var target = GlobalLock(memory);
            if (target != 0)
            {
                Marshal.Copy(characters, 0, target, characters.Length);
                GlobalUnlock(memory);
                if (EmptyClipboard() && SetClipboardData(UnicodeText, memory) != 0) return true;
            }
            GlobalFree(memory);
            return false;
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static string? Get()
    {
        if (!IsClipboardFormatAvailable(UnicodeText) || !TryOpen()) return null;
        try
        {
            var memory = GetClipboardData(UnicodeText);
            var source = memory == 0 ? 0 : GlobalLock(memory);
            if (source == 0) return null;
            try
            {
                var text = Marshal.PtrToStringUni(source, (int)(GlobalSize(memory) / sizeof(char)));
                var end = text.IndexOf('\0');
                return end >= 0 ? text[..end] : text;
            }
            finally
            {
                GlobalUnlock(memory);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static bool TryOpen()
    {
        for (var i = 0; i < 10; i++)
        {
            if (OpenClipboard(0)) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetClipboardData(uint format, nint memory);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint GetClipboardData(uint format);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalFree(nint memory);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nuint GlobalSize(nint memory);
}
