using Droll.Server.Configuration;
using Droll.Server.Models;
using System.Diagnostics;
using System.Threading.Channels;

namespace Droll.Server.Inference;

public enum JobState { Waiting, Loading, Reading, Writing }

public class Job(string owner, string model)
{
    public string Owner { get; } = owner;
    public string Model { get; } = model;
    public Stopwatch Clock { get; } = Stopwatch.StartNew();
    public JobState State { get; internal set; }
    public double Progress { get; internal set; }
    public int Tokens { get; internal set; }
    internal Stopwatch Writing { get; } = new();
    public double TokensPerSecond => Writing.Elapsed.TotalSeconds > 0.2 ? Tokens / Writing.Elapsed.TotalSeconds : 0;
}

public class ModelNotFoundException(string id) : Exception(id.Length == 0 ? "No model is installed on the server." : $"The model '{id}' is not installed on the server.");

public sealed class ModelManager(ModelLibrary library, SettingsStore settings, ServerLog log) : IAsyncDisposable
{
    private class Slot(LoadedModel model, long gpuBytes)
    {
        public LoadedModel Model { get; } = model;
        public long GpuBytes { get; } = gpuBytes;
        public SemaphoreSlim Turn { get; } = new(1);
        public long LastUsed { get; set; } = Stopwatch.GetTimestamp();
        public bool Unloaded { get; set; }
    }

    private readonly object _lock = new();
    private readonly SemaphoreSlim _loading = new(1);
    private readonly List<Slot> _slots = [];
    private readonly List<Job> _jobs = [];
    private readonly CancellationTokenSource _shutdown = new();
    private long _tokensWritten;
    private int _requests;

    public string? LoadingModel { get; private set; }
    public float LoadingProgress { get; private set; }
    public long TokensWritten => Interlocked.Read(ref _tokensWritten);
    public int Requests => _requests;

    public List<LoadedModel> Loaded
    {
        get { lock (_lock) return [.. _slots.Select(s => s.Model)]; }
    }

    public List<Job> Jobs
    {
        get { lock (_lock) return [.. _jobs]; }
    }

    public int ContextFor(ModelInfo info)
    {
        var options = settings.Current.OptionsFor(info.Id);
        return Loaded.FirstOrDefault(m => m.Info.Id == info.Id && m.Options.SameLoadOptions(options))?.ContextSize
            ?? OffloadPlanner.ContextSize(info, options, GpuBytesFor(info.Id));
    }

    public bool IsLoaded(string id) => Loaded.Any(m => m.Info.Id == id);

    public async Task LoadAsync(string id, CancellationToken token) => (await TakeTurnAsync(id, null, token)).Turn.Release();

    public async Task UnloadAsync(string id)
    {
        await _loading.WaitAsync();
        try
        {
            Slot? slot;
            lock (_lock) slot = _slots.FirstOrDefault(s => s.Model.Info.Id == id);
            if (slot != null) await UnloadAsync(slot);
        }
        finally
        {
            _loading.Release();
        }
    }

    public async Task<ChannelReader<GenerationEvent>> StartAsync(string modelId, string owner, Func<ModelOptions, ChatRequest> createRequest, CancellationToken token)
    {
        var job = new Job(owner, modelId);
        lock (_lock) _jobs.Add(job);
        Interlocked.Increment(ref _requests);
        var stop = CancellationTokenSource.CreateLinkedTokenSource(token, _shutdown.Token);
        Slot? slot = null;
        void End()
        {
            lock (_lock) _jobs.Remove(job);
            if (slot != null)
            {
                slot.LastUsed = Stopwatch.GetTimestamp();
                slot.Turn.Release();
            }
            stop.Dispose();
        }

        ChatRequest request;
        try
        {
            request = createRequest(settings.Current.OptionsFor(modelId)); // before loading, so mistakes are reported right away
            slot = await TakeTurnAsync(modelId, job, stop.Token);
        }
        catch
        {
            End();
            throw;
        }

        var channel = Channel.CreateUnbounded<GenerationEvent>(new() { SingleReader = true, SingleWriter = true });
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = slot.Model;
        _ = Task.Factory.StartNew(() =>
        {
            Exception? error = null;
            try
            {
                model.Generate(request, e =>
                {
                    accepted.TrySetResult();
                    Track(job, e);
                    channel.Writer.TryWrite(e);
                }, stop.Token);
            }
            catch (Exception e)
            {
                error = e;
                if (e is not (OperationCanceledException or ChatRequestException)) log.Error("model", model.Info.Id, e);
            }
            End();
            if (error != null) accepted.TrySetException(error);
            channel.Writer.TryComplete(error);
        }, TaskCreationOptions.LongRunning);
        await accepted.Task;
        return channel.Reader;
    }

    public async Task RunIdleUnloadAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(_shutdown.Token))
            {
                var minutes = settings.Current.IdleUnloadMinutes;
                if (minutes <= 0) continue;
                List<Slot> idle;
                lock (_lock) idle = [.. _slots.Where(s => s.Turn.CurrentCount > 0 && Stopwatch.GetElapsedTime(s.LastUsed).TotalMinutes >= minutes)];
                foreach (var slot in idle) await UnloadAsync(slot.Model.Info.Id);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdown.CancelAsync();
        foreach (var model in Loaded) await UnloadAsync(model.Info.Id);
    }

    private void Track(Job job, GenerationEvent e)
    {
        switch (e)
        {
            case PromptProgress p:
                job.State = JobState.Reading;
                job.Progress = p.Total == 0 ? 1 : (double)p.Done / p.Total;
                if (p.Done >= p.Total) job.Writing.Restart();
                break;
            case ReasoningDelta or ContentDelta or ToolCallStarted or ToolArgumentsDelta:
                job.State = JobState.Writing;
                job.Tokens++;
                Interlocked.Increment(ref _tokensWritten);
                break;
            case Finished f:
                log.Info("model", $"{job.Owner}: {f.Usage.PromptTokens} tokens read ({f.Usage.CachedTokens} remembered) in {f.Usage.PromptTime.TotalSeconds:0.0}s, "
                    + $"{f.Usage.CompletionTokens} written at {f.Usage.TokensPerSecond:0.0}/s, {(f.Looped ? "stopped because it repeated itself" : f.Reason)}");
                break;
        }
    }

    private async Task<Slot> TakeTurnAsync(string id, Job? job, CancellationToken token)
    {
        while (true)
        {
            var slot = await GetOrLoadAsync(id, job, token);
            if (job != null) job.State = JobState.Waiting;
            await slot.Turn.WaitAsync(token);
            if (!slot.Unloaded) return slot;
            slot.Turn.Release();
        }
    }

    private async Task<Slot> GetOrLoadAsync(string id, Job? job, CancellationToken token)
    {
        Slot? Find()
        {
            lock (_lock) return _slots.FirstOrDefault(s => s.Model.Info.Id == id && s.Model.Options.SameLoadOptions(settings.Current.OptionsFor(id)));
        }

        var loaded = Find();
        if (loaded != null) return loaded;
        await _loading.WaitAsync(token);
        try
        {
            loaded = Find();
            if (loaded != null) return loaded;
            var info = library.Find(id) ?? throw new ModelNotFoundException(id);
            if (job != null) job.State = JobState.Loading;

            while (true)
            {
                Slot? leaving;
                lock (_lock) leaving = NextToUnload(id);
                if (leaving == null) break;
                await UnloadAsync(leaving);
            }

            var freeBefore = FreeGpuBytes;
            var model = await LoadAsync(info, job, token);
            var slot = new Slot(model, Math.Max(0, freeBefore - FreeGpuBytes));
            lock (_lock) _slots.Add(slot);
            return slot;
        }
        finally
        {
            _loading.Release();
        }
    }

    private int MaxLoaded => Math.Max(1, settings.Current.MaxLoadedModels);
    private static long FreeGpuBytes => NativeRuntime.Gpu()?.FreeBytes ?? 0;

    // The caller holds _lock
    private Slot? NextToUnload(string id) =>
        _slots.FirstOrDefault(s => s.Model.Info.Id == id)
        ?? (_slots.Count >= MaxLoaded ? _slots.MinBy(s => s.LastUsed) : null);

    private long GpuBytesFor(string id)
    {
        var free = FreeGpuBytes;
        lock (_lock)
        {
            var leaving = NextToUnload(id);
            var staying = leaving == null ? _slots.Count : _slots.Count - 1;
            return (free + (leaving?.GpuBytes ?? 0)) / Math.Max(1, MaxLoaded - staying);
        }
    }

    private async Task<LoadedModel> LoadAsync(ModelInfo info, Job? job, CancellationToken token)
    {
        var options = settings.Current.OptionsFor(info.Id);
        var contextSize = OffloadPlanner.ContextSize(info, options, GpuBytesFor(info.Id));
        var plan = OffloadPlanner.Plan(info, contextSize, options.GpuLayers, FreeGpuBytes);
        LoadingProgress = 0;
        LoadingModel = info.Id;
        var progress = new InlineProgress(p =>
        {
            LoadingProgress = p;
            if (job != null) job.Progress = p;
        });
        try
        {
            while (true)
            {
                log.Info("model", $"Loading {info.Id} ({Format.Bytes(info.SizeBytes)}, {plan})");
                var clock = Stopwatch.StartNew();
                try
                {
                    var model = await LoadedModel.LoadAsync(info, options, contextSize, plan, progress, token);
                    log.Info("model", $"{info.Id} is loaded after {clock.Elapsed.TotalSeconds:0.0}s, context {model.ContextSize}");
                    return model;
                }
                catch (InvalidOperationException e) when (options.ContextSize == ModelOptions.AutoContext && contextSize > OffloadPlanner.SmallestContext && OutOfMemory(e.Message))
                {
                    log.Warn("model", $"{info.Id} did not fit with a context of {contextSize}: {e.Message}");
                    contextSize = Math.Max(OffloadPlanner.SmallestContext, contextSize / 2);
                }
                catch (InvalidOperationException e) when (plan.GpuLayers > 0 && options.GpuLayers == ModelOptions.AutoGpuLayers && OutOfMemory(e.Message))
                {
                    log.Warn("model", $"{info.Id} did not fit: {e.Message}");
                    plan = plan.GpuLayers < 4 ? OffloadPlan.CpuOnly(plan.TotalLayers) : plan with { GpuLayers = plan.GpuLayers * 2 / 3 };
                }
            }
        }
        finally
        {
            LoadingModel = null;
        }
    }

    private static bool OutOfMemory(string error) =>
        new[] { "memory", "alloc", "failed to create context", "failed to initialize the context", "buffer" }.Any(s => error.Contains(s, StringComparison.OrdinalIgnoreCase));

    // The caller holds _loading
    private async Task UnloadAsync(Slot slot)
    {
        await slot.Turn.WaitAsync();
        slot.Unloaded = true;
        lock (_lock) _slots.Remove(slot);
        slot.Model.Dispose();
        slot.Turn.Release();
        log.Info("model", $"Unloaded {slot.Model.Info.Id}");
    }

    private class InlineProgress(Action<float> report) : IProgress<float>
    {
        public void Report(float value) => report(value);
    }
}
