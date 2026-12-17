using System.Diagnostics;

namespace Droll.Client.Tui;

public sealed class RunningWork : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly long _started = Stopwatch.GetTimestamp();

    public RunningWork(Func<CancellationToken, Task> work, Action<Exception?> onFinished)
    {
        Completion = Task.Run(async () =>
        {
            Exception? problem = null;
            try
            {
                await work(_stop.Token);
            }
            catch (Exception e)
            {
                problem = e;
            }
            onFinished(problem);
        }, CancellationToken.None);
    }

    public Task Completion { get; }
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_started);
    public bool IsStopping => _stop.IsCancellationRequested;
    public void Stop() => _stop.Cancel();
    public void Dispose() => _stop.Dispose();
}
