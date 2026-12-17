using Droll.Client.Agents;
using Droll.Client.Configuration;
using Droll.Client.Connection;
using Droll.Client.Tools;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace Droll.Tests.Client;

public sealed class AgentTeamTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N"))).FullName;
    private readonly List<AgentProfile> _agents = [Profile("small@A"), Profile("large@B")];
    private readonly Queue<StreamEvent[]> _script = [];
    private readonly List<(string Agent, CompletionRequest Request)> _requests = [];
    private readonly AgentTeam _team;
    private TaskCompletionSource _gate = new();

    public AgentTeamTests()
    {
        _gate.SetResult();
        File.WriteAllText(Path.Combine(_root, "a.txt"), "one\n");
        _team = new AgentTeam(() => _agents, ChatAsync, new Workspace(_root));
    }

    public void Dispose() => Directory.Delete(_root, true);

    private static AgentProfile Profile(string name) => new(name, new SavedServer("https://a:5443/", "AA", "A"), new ModelDto(name, "model", "droll", true, true, 8000, true, "", "", 0));

    private async IAsyncEnumerable<StreamEvent> ChatAsync(AgentProfile agent, CompletionRequest request, [EnumeratorCancellation] CancellationToken token)
    {
        lock (_requests) _requests.Add((agent.Name, request with { Messages = [.. request.Messages!] }));
        await _gate.Task.WaitAsync(token);
        if (_script.Count == 0) throw new ServerUnreachableException("Nothing answers.");
        foreach (var e in _script.Dequeue()) yield return e;
    }

    private void Says(string text) => _script.Enqueue([new AnswerPart(new AnswerDto { Content = text }), new AnswerEnd("stop")]);
    private void Reads(string path) => _script.Enqueue([new AnswerPart(new AnswerDto { ToolCalls = [new(0, "1", "function", new("read_file", $$"""{"path": "{{path}}"}"""))] }), new AnswerEnd("tool_calls")]);

    private static ToolArguments Arguments(string agent, string name, string text) => new(new JsonObject { ["agent"] = agent, [name] = text });

    private static async Task<ToolResult> RunAsync(Tool tool, ToolArguments arguments, List<string>? output = null) =>
        await (await tool.PlanAsync(arguments, default)).Run(text => output?.Add(text), default);

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition());
    }

    [Fact]
    public async Task An_expert_reads_the_project_and_answers()
    {
        Reads("a.txt");
        Says("It says one.");
        var steps = new List<string>();
        var result = await RunAsync(new AskExpertTool(_team, new ToolLimits()), Arguments("large@B", "question", "What is in a.txt?"), steps);
        Assert.Equal(("It says one.", "answered after 1 step", false), (result.Text, result.Summary, result.Failed));
        Assert.Equal(["Read a.txt\n"], steps);
        Assert.All(_requests, r => Assert.Equal("large@B", r.Agent));
        Assert.Equal("What is in a.txt?", Conversation.TextOf(_requests[0].Request.Messages![1]));
        Assert.Equal(["list_files", "search", "read_file"], _requests[0].Request.Tools!.Select(t => t.Function!["name"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Only_agents_that_are_there_can_be_asked()
    {
        var tool = new AskExpertTool(_team, new ToolLimits());
        Assert.Equal("""["small@A","large@B"]""", tool.Parameters["properties"]!["agent"]!["enum"]!.ToJsonString());
        var unknown = await Assert.ThrowsAsync<ToolException>(() => RunAsync(tool, Arguments("huge@C", "question", "?")));
        Assert.Contains("small@A, large@B", unknown.Message);
        var offline = await Assert.ThrowsAsync<ToolException>(() => RunAsync(tool, Arguments("small@A", "question", "?")));
        Assert.Contains("small@A could not answer. Nothing answers.", offline.Message);
        Assert.True(tool.IsAvailable);
        _agents.Clear();
        Assert.False(tool.IsAvailable);
    }

    [Fact]
    public async Task Background_tasks_send_their_result()
    {
        var finished = 0;
        var tasks = new BackgroundTasks(_team, new ToolLimits()) { OnResult = () => finished++ };
        _gate = new TaskCompletionSource();
        Says("All good.");
        var result = await RunAsync(new StartTaskTool(_team, tasks), Arguments("small@A", "task", "Review a.txt\ncarefully"));
        Assert.Equal("task 1", result.Summary);
        Assert.Equal("small@A", Assert.Single(tasks.Running).Agent.Name);
        Assert.False(tasks.HasResults);

        _gate.SetResult();
        await WaitUntil(() => finished == 1);
        Assert.Empty(tasks.Running);
        var text = Assert.Single(tasks.TakeResults());
        Assert.Equal("(Background task 1 by small@A is finished: Review a.txt carefully)\n\nAll good.", text);
        Assert.True(Agent.IsInternal(text));
        Assert.False(tasks.HasResults);

        tasks.Start(_agents[0], "Again");
        await WaitUntil(() => finished == 2);
        Assert.Contains("task 2 by small@A failed: Again)\n\nsmall@A could not answer.", Assert.Single(tasks.TakeResults()));
    }

    [Fact]
    public async Task Stopped_tasks_are_reported_but_do_not_call_back()
    {
        var finished = 0;
        var tasks = new BackgroundTasks(_team, new ToolLimits()) { OnResult = () => finished++ };
        _gate = new TaskCompletionSource();
        for (var i = 0; i < BackgroundTasks.MaxRunning; i++) tasks.Start(_agents[0], "Wait");
        Assert.Throws<ToolException>(() => tasks.Start(_agents[0], "One too many"));
        await WaitUntil(() => { lock (_requests) return _requests.Count == BackgroundTasks.MaxRunning; });
        tasks.StopAll();
        Assert.Empty(tasks.Running);
        Assert.Contains("was stopped by the user", tasks.TakeResults()[0]);
        _gate.SetResult();
        await Task.Delay(100);
        Assert.False(tasks.HasResults);
        Assert.Equal(0, finished);
    }
}
