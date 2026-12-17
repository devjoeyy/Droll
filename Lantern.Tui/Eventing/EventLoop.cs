namespace Lantern.Tui.Eventing;

public class EventLoop
{
    private class Source(IEventSource events)
    {
        public IEventSource Events => events;
        public int WaitingCount { get; set; }
        public int? LatestWaitingIndex { get; set; }
    }

    private const int PauseMilliseconds = 8;
    private const int PatienceMilliseconds = 1000;

    private readonly Lock _lock = new();
    private readonly List<Source> _sources = [];
    private List<EventBase> _waiting = [];
    private readonly SemaphoreSlim _arrived = new(0, 1);

    private Task _collecting = Task.CompletedTask;
    private CancellationTokenSource _stop = new();

    public void AddAndBegin(IEventSource source)
    {
        source.Begin();
        lock (_lock) _sources.Add(new Source(source));
    }

    internal void Start()
    {
        _stop = new CancellationTokenSource();
        var stop = _stop.Token;
        _collecting = Task.Factory.StartNew(() => CollectUntil(stop), TaskCreationOptions.LongRunning);
    }

    internal async Task Stop()
    {
        _stop.Cancel();
        await Task.WhenAny(_collecting, Task.Delay(PatienceMilliseconds));
        lock (_lock)
        {
            foreach (var source in _sources) source.Events.End();
            _sources.Clear();
            _waiting.Clear();
        }
    }

    internal Task WaitAsync(int milliseconds) => _arrived.WaitAsync(milliseconds);

    internal List<EventBase> TakeWaiting()
    {
        if (_collecting.IsFaulted) _collecting.GetAwaiter().GetResult();
        lock (_lock)
        {
            var taken = _waiting;
            _waiting = [];
            foreach (var source in _sources)
            {
                source.WaitingCount = 0;
                source.LatestWaitingIndex = null;
            }
            return taken;
        }
    }

    private void CollectUntil(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Collect();
            stop.WaitHandle.WaitOne(PauseMilliseconds);
        }
    }

    internal void Collect()
    {
        List<Source> sources;
        lock (_lock) sources = [.. _sources];
        foreach (var source in sources)
        {
            var room = RoomFor(source);
            for (var i = 0; i < room && source.Events.TryRead(out var next); i++) Add(next, source);
        }
    }

    private int RoomFor(Source source)
    {
        lock (_lock) return source.Events.Limit - source.WaitingCount;
    }

    private void Add(EventBase next, Source source)
    {
        lock (_lock)
        {
            var latest = source.LatestWaitingIndex;
            if (latest != null && next.Replaces(_waiting[latest.Value]))
            {
                _waiting[latest.Value] = next;
                return;
            }
            source.LatestWaitingIndex = _waiting.Count;
            source.WaitingCount++;
            _waiting.Add(next);
            if (_arrived.CurrentCount == 0) _arrived.Release();
        }
    }
}
