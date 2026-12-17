using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace Lantern.Tui.Working;

public class WorkQueue
{
    private static readonly TimeSpan CancelPatience = TimeSpan.FromSeconds(5);
    private readonly List<BackgroundWorker> _activeWorkers = [];
    private readonly ConcurrentQueue<BackgroundWorker> _queuedWorkers = new();

    public int MaxConcurrency { get; set; } = 4;
    public Action<Exception>? OnError { get; set; }

    public BackgroundWorker Enqueue(BackgroundWorker worker)
    {
        _queuedWorkers.Enqueue(worker);
        return worker;
    }

    public BackgroundWorker Enqueue(Action work) => Enqueue(BackgroundWorker.Create(work));
    public BackgroundWorker Enqueue(Action<CancellationToken> work) => Enqueue(BackgroundWorker.Create(work));

    public void Update()
    {
        RemoveFinished();
        StartQueued();
    }

    public bool CancelAll()
    {
        _activeWorkers.ForEach(a => a.Cancel());
        try
        {
            return Task.WaitAll([.. _activeWorkers.Select(a => a.Wait())], CancelPatience);
        }
        catch (AggregateException)
        {
            return true;
        }
        finally
        {
            _queuedWorkers.Clear();
            _activeWorkers.Clear();
        }
    }

    private void RemoveFinished()
    {
        foreach (var worker in _activeWorkers.Where(w => w.Finished).ToList())
        {
            _activeWorkers.Remove(worker);
            if (worker.Error != null) Report(worker.Error);
        }
    }

    private void Report(Exception error)
    {
        if (OnError != null) OnError(error);
        else ExceptionDispatchInfo.Throw(error);
    }

    private void StartQueued()
    {
        while (_activeWorkers.Count < MaxConcurrency && _queuedWorkers.TryDequeue(out var worker))
        {
            _activeWorkers.Add(worker);
            worker.Start();
        }
    }
}
