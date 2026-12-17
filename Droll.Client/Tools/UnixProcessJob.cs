using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Droll.Client.Tools;

internal sealed class UnixProcessJob : ProcessJob
{
    private const int KillSignal = 9;
    private static readonly string? SetSid = Programs.OnPath("setsid").FirstOrDefault();

    public override void Start(Process process)
    {
        if (SetSid != null) RunInOwnGroup(process.StartInfo, SetSid);
        process.Start();
    }

    public override void Kill(Process process)
    {
        base.Kill(process);
        KillGroup(process.Id);
    }

    private static void RunInOwnGroup(ProcessStartInfo start, string setSid)
    {
        start.ArgumentList.Insert(0, start.FileName);
        start.FileName = setSid;
    }

    private static void KillGroup(int id) => SendSignal(-id, KillSignal);

    [DllImport("libc", EntryPoint = "kill")]
    private static extern int SendSignal(int processOrNegativeGroup, int signal);
}
