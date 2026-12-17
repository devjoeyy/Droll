using System.ComponentModel;
using System.Diagnostics;

namespace Droll.Client.Tools;

public abstract class ProcessJob : IDisposable
{
    public static ProcessJob Create() => OperatingSystem.IsWindows() ? new WindowsProcessJob() : new UnixProcessJob();

    public abstract void Start(Process process);

    public virtual void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
        {
        }
    }

    public virtual void Dispose() { }
}
