using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Droll.Client.Tools;

internal sealed class WindowsProcessJob : ProcessJob
{
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;
    private IntPtr _job = CreateJobObjectW(IntPtr.Zero, null);

    public WindowsProcessJob()
    {
        var limits = new JobLimits { Flags = KillOnJobClose };
        if (_job != IntPtr.Zero && !SetInformationJobObject(_job, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<JobLimits>())) Close();
    }

    public override void Start(Process process)
    {
        process.Start();
        if (_job != IntPtr.Zero && !process.HasExited && !AssignProcessToJobObject(_job, process.Handle)) Close();
    }

    public override void Kill(Process process)
    {
        if (_job != IntPtr.Zero) TerminateJobObject(_job, 1);
        base.Kill(process);
    }

    public override void Dispose() => Close();

    private void Close()
    {
        if (_job != IntPtr.Zero) CloseHandle(_job);
        _job = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcesses;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits information, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(IntPtr job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
