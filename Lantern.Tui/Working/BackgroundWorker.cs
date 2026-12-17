
namespace Lantern.Tui.Working;

public class BackgroundWorker
{
    private readonly Action<CancellationToken> _work;
    private bool _started;
    private Task? _task;
    private CancellationTokenSource _ct = new();
    public BackgroundWorker(Action work) : this(_ => work()) { }

    public BackgroundWorker(Action<CancellationToken> work)
    {
        _work = work;
    }

    public void Start()
    {
        if (_started) return;
        _started = true;
        _task = Task.Run(() => _work(_ct.Token), _ct.Token);
    }

    public void Cancel()
    {
        _ct.Cancel();
    }

    public async Task Wait()
    {
        if (_task != null) await _task;
    }

    public bool Finished => _task?.IsCompleted ?? false;
    public Exception? Error => _task?.Exception?.InnerException;

    public static BackgroundWorker Create(Action work) => new(work);
    public static BackgroundWorker Create(Action<CancellationToken> work) => new(work);
}
