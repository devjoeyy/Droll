using Droll.Client.Tools;
using System.ComponentModel;
using System.Diagnostics;

namespace Droll.Client.Connection;

public static class Browser
{
    private const string OpenSilently = "exec setsid xdg-open \"$0\" < /dev/null > /dev/null 2>&1";

    public static bool TryOpen(Uri address)
    {
        if (OperatingSystem.IsLinux() && !Programs.OnPath("xdg-open").Any()) return false;
        try
        {
            using var _ = Process.Start(OperatingSystem.IsLinux() ? OnLinux(address) : WithShell(address));
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static ProcessStartInfo OnLinux(Uri address) => new("/bin/sh", ["-c", OpenSilently, address.AbsoluteUri]);
    private static ProcessStartInfo WithShell(Uri address) => new(address.AbsoluteUri) { UseShellExecute = true };
}
