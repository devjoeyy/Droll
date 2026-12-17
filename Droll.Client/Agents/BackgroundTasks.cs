using Droll.Client.Tools;
using System.Diagnostics;

namespace Droll.Client.Agents;

public class BackgroundTask(int number, AgentProfile agent, string request)
{
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly CancellationTokenSource _stop = new();

    public int Number => number;
    public AgentProfile Agent => agent;
    public string Request => request;
    public string LastStep { get; set; } = "Thinking";
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_started);
    public CancellationToken Stopped => _stop.Token;
    public void Stop() => _stop.Cancel();
}

public class BackgroundTasks(AgentTeam team, ToolLimits limits)
{
    public const int MaxRunning = 3;
    private const int MaxTitle = 100;
    private const string ResultStart = "(Background task ";

    private readonly object _lock = new();
    private readonly List<BackgroundTask> _running = [];
    private readonly List<string> _results = [];
    private int _lastNumber;

    public Action? OnResult { get; init; }

    public static bool IsResult(string text) => text.StartsWith(ResultStart);

    public IReadOnlyList<BackgroundTask> Running
    {
        get { lock (_lock) return [.. _running]; }
    }

    public bool HasResults
    {
        get { lock (_lock) return _results.Count > 0; }
    }

    public BackgroundTask Start(AgentProfile agent, string request)
    {
        BackgroundTask task;
        lock (_lock)
        {
            if (_running.Count >= MaxRunning) throw new ToolException($"{MaxRunning} background tasks are running already. Wait for a result before you start another one.");
            task = new BackgroundTask(++_lastNumber, agent, request);
            _running.Add(task);
        }
        Task.Run(() => RunAsync(task));
        return task;
    }

    public IReadOnlyList<string> TakeResults()
    {
        lock (_lock)
        {
            string[] results = [.. _results];
            _results.Clear();
            return results;
        }
    }

    public void StopAll()
    {
        foreach (var task in Running)
            if (TryFinish(task, "was stopped by the user", "There is no result.")) task.Stop();
    }

    public void Clear()
    {
        StopAll();
        TakeResults();
    }

    private async Task RunAsync(BackgroundTask task)
    {
        var outcome = "is finished";
        string result;
        try
        {
            result = limits.Cut(await team.RunAsync(task.Agent, task.Request, step => task.LastStep = step, task.Stopped));
        }
        catch (Exception e)
        {
            outcome = "failed";
            result = e.Message;
        }
        if (TryFinish(task, outcome, result)) OnResult?.Invoke();
    }

    private bool TryFinish(BackgroundTask task, string outcome, string result)
    {
        lock (_lock)
        {
            if (!_running.Remove(task)) return false;
            _results.Add($"{ResultStart}{task.Number} by {task.Agent.Name} {outcome}: {TitleOf(task)})\n\n{result}");
            return true;
        }
    }

    private static string TitleOf(BackgroundTask task)
    {
        var title = task.Request.ReplaceLineEndings(" ").Trim();
        if (title.Length <= MaxTitle) return title;
        var lastSpace = title.LastIndexOf(' ', MaxTitle);
        return title[..(lastSpace > 0 ? lastSpace : MaxTitle)] + " ...";
    }
}
