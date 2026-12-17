using Droll.Client.Agents;
using Droll.Client.Connection;
using Droll.Client.Tools;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Droll.Tests.Client;

public sealed class AgentTests : IDisposable, IAgentView
{
    private record PressEscape(CancellationTokenSource Source) : StreamEvent;

    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N"))).FullName;
    private readonly Queue<Func<CompletionRequest, StreamEvent[]>> _script = [];
    private readonly List<CompletionRequest> _requests = [];
    private readonly Queue<Decision> _decisions = [];
    private readonly List<(string Target, ToolKind Kind)> _asked = [];
    private readonly List<ToolResult> _results = [];
    private readonly List<string> _notices = [];
    private readonly List<string> _taskResults = [];
    private readonly Queue<string> _finishedTasks = [];
    private readonly Agent _agent;

    public AgentTests()
    {
        var workspace = new Workspace(_root);
        var history = new FileHistory();
        var limits = new ToolLimits();
        File.WriteAllText(Path.Combine(_root, "a.txt"), "one\n");
        _agent = new Agent(ChatAsync, [new ReadFileTool(workspace, limits), new EditFileTool(workspace, history), new CommandTool(workspace, limits, CommandShell.Find())], history, this)
        {
            Conversation = new Conversation { System = "system" },
            Model = new ModelDto("m", "model", "droll", true, true, 8000, true, "", "", 0),
            TakeTaskResults = () => _finishedTasks.TryDequeue(out var result) ? [result] : [],
        };
    }

    public void Dispose() => Directory.Delete(_root, true);

    private async IAsyncEnumerable<StreamEvent> ChatAsync(CompletionRequest request, [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var call in request.Messages!.SelectMany(m => m.ToolCalls ?? [])) using (JsonDocument.Parse(call.Function!.Arguments!)) { }
        _requests.Add(request with { Messages = [.. request.Messages!] });
        foreach (var e in _script.Dequeue()(request))
        {
            await Task.Yield();
            if (e is PressEscape escape) escape.Source.Cancel();
            token.ThrowIfCancellationRequested();
            yield return e;
        }
    }

    private void Says(string text, int tokens = 100, string reason = "stop") => _script.Enqueue(_ => [new AnswerPart(new AnswerDto { Content = text }), new AnswerEnd(reason), Used(tokens)]);

    private void Calls(string name, string arguments, int tokens = 100, string reason = "tool_calls")
    {
        var id = Guid.NewGuid().ToString("N");
        _script.Enqueue(_ =>
        [
            new AnswerPart(new AnswerDto { ReasoningContent = "hm" }),
            new AnswerPart(new AnswerDto { ToolCalls = [new(0, id, "function", new(name, ""))] }),
            .. arguments.Chunk(5).Select(c => new AnswerPart(new AnswerDto { ToolCalls = [new(0, null, null, new(null, new string(c)))] })),
            new AnswerEnd(reason), Used(tokens),
        ]);
    }

    private static AnswerUsage Used(int tokens) => new(new UsageDto(tokens, 0, tokens, new PromptDetailsDto(0), 50));
    private string LastMessage(int request) => Conversation.TextOf(_requests[request].Messages![^1]);

    [Fact]
    public async Task Works_until_the_model_is_done()
    {
        Calls("read_file", """{"path": "a.txt"}""");
        Calls("edit_file", """{"path": "a.txt", "old_text": "one", "new_text": "two"}""");
        Says("Done.");
        _decisions.Enqueue(Decision.Allow);
        await _agent.RunAsync("change it", default);

        Assert.Equal("two\n", File.ReadAllText(Path.Combine(_root, "a.txt")));
        Assert.Equal("1|one\n", LastMessage(1));
        Assert.Equal(("a.txt", ToolKind.Edit), Assert.Single(_asked));
        var assistant = _requests[2].Messages![2];
        Assert.Equal(("hm", """{"path": "a.txt"}"""), (assistant.ReasoningContent, assistant.ToolCalls![0].Function!.Arguments));
        Assert.Equal(["user", "assistant", "tool", "assistant", "tool", "assistant"], _agent.Conversation.Messages.Select(m => m.Role!));
    }

    [Fact]
    public async Task Results_of_background_tasks_arrive_between_answers()
    {
        const string Result = "(Background task 1 by expert is finished: look)\n\nIt is fine.";
        _script.Enqueue(_ =>
        {
            _finishedTasks.Enqueue(Result);
            return [new AnswerPart(new AnswerDto { ToolCalls = [new(0, "1", "function", new("read_file", """{"path": "a.txt"}"""))] }), new AnswerEnd("tool_calls"), Used(7500)];
        });
        Says("SUMMARY");
        Says("Done.");
        await _agent.RunAsync("look at it", default);
        Assert.Equal([Result], _taskResults);
        Assert.Equal(Result, LastMessage(2));
        Assert.EndsWith("word for word:\nlook at it\n\nContinue with it.", Conversation.TextOf(_requests[2].Messages![1]));
        Assert.Equal("Done.", _agent.FinalAnswer);

        _finishedTasks.Enqueue(Result);
        Says("Thanks.");
        await _agent.ContinueAsync(default);
        Assert.Equal(Result, LastMessage(3));
    }

    [Fact]
    public async Task A_model_that_stays_stuck_is_stopped()
    {
        for (var i = 0; i < 10; i++) Calls("edit_file", """{"path": "a.txt", "new_text": "again again""", reason: "length");
        await _agent.RunAsync("go", default);
        Assert.Equal(3, _requests.Count);
        Assert.Contains("stuck", _notices[^1]);
        Assert.All(_agent.Conversation.Messages.Skip(1), m => Assert.True(Agent.IsInternal(Conversation.TextOf(m))));
        Assert.Equal("one\n", File.ReadAllText(Path.Combine(_root, "a.txt")));
    }

    [Fact]
    public async Task No_means_no()
    {
        Calls("edit_file", """{"path": "a.txt", "old_text": "one", "new_text": "two"}""");
        _decisions.Enqueue(Decision.Deny);
        await _agent.RunAsync("change it", default);
        Assert.Equal("one\n", File.ReadAllText(Path.Combine(_root, "a.txt")));
        Assert.Single(_requests);
        Assert.Equal("tool", _agent.Conversation.Messages[^1].Role);
    }

    [Fact]
    public async Task Only_the_same_command_is_allowed_again()
    {
        Calls("run_command", """{"command": "echo a"}""");
        Calls("run_command", """{"command": "echo a"}""");
        Calls("run_command", """{"command": "echo a; echo b"}""");
        _decisions.Enqueue(Decision.AllowAlways);
        _decisions.Enqueue(Decision.Deny);
        await _agent.RunAsync("go", default);
        Assert.Equal(["echo a", "echo a; echo b"], _asked.Select(a => a.Target));
    }

    [Fact]
    public async Task Modes()
    {
        _agent.Mode = AgentMode.Plan;
        Calls("edit_file", """{"path": "a.txt", "old_text": "one", "new_text": "two"}""");
        Calls("run_command", """{"command": "echo a"}""");
        Says("I would change it.");
        await _agent.RunAsync("change it", default);
        Assert.Equal("one\n", File.ReadAllText(Path.Combine(_root, "a.txt")));
        Assert.All(_results, r => Assert.True(r.Failed));

        _agent.Mode = AgentMode.AcceptEdits;
        Calls("edit_file", """{"path": "a.txt", "old_text": "one", "new_text": "two"}""");
        Says("Done.");
        await _agent.RunAsync("do it", default);
        Assert.Equal("two\n", File.ReadAllText(Path.Combine(_root, "a.txt")));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Mistakes_go_back_to_the_model()
    {
        Calls("no_such_tool", "{}");
        Calls("read_file", """{"path": "../x"}""");
        Calls("read_file", """{"path": "a.t""");
        for (var i = 0; i < 3; i++) Calls("read_file", """{"path": "a.txt"}""");
        _script.Enqueue(_ => [new AnswerEnd("stop"), Used(1)]);
        Says("ok");
        await _agent.RunAsync("go", default);
        Assert.Contains("no tool called", LastMessage(1));
        Assert.Contains("outside the project", LastMessage(2));
        Assert.Contains("cut off", LastMessage(3));
        Assert.Contains("several times", LastMessage(6));
        Assert.Contains("did not answer", LastMessage(7));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(7500)]
    public async Task The_request_survives_every_summary(int tokens)
    {
        Calls("edit_file", """{"path": "a.txt", "new_text": "again""", tokens, "length");
        if (tokens > 1000) Says("What happened so far.");
        for (var i = 0; i < 2; i++)
        {
            Calls("read_file", $$"""{"path": "a.txt", "offset": {{i + 1}}}""", tokens: 7500);
            Says("What happened so far.");
        }
        Says("Done.");
        await _agent.RunAsync("build the sleigh", default);
        Assert.Empty(_script);
        var first = _agent.Conversation.Messages[0];
        Assert.NotNull(Agent.SummaryIn(Conversation.TextOf(first)));
        Assert.EndsWith("word for word:\nbuild the sleigh\n\nContinue with it.", Conversation.TextOf(first));
    }

    [Fact]
    public async Task A_full_context_becomes_a_summary()
    {
        Says("First answer", tokens: 1000);
        await _agent.RunAsync("first", default);

        Calls("read_file", """{"path": "a.txt"}""", tokens: 7000);
        Says("SUMMARY");
        Says("Done.", tokens: 500);
        await _agent.RunAsync("second", default);

        var summary = _requests[2];
        Assert.Null(summary.Tools);
        var after = _requests[3].Messages!;
        Assert.Equal(["system", "user", "assistant", "tool"], after.Select(m => m.Role!));
        Assert.Contains("SUMMARY", Conversation.TextOf(after[1]));
        Assert.Contains("second", Conversation.TextOf(after[1]));
        Assert.True(_agent.UsedTokens < 1000);
    }

    [Fact]
    public async Task The_context_of_the_loaded_model_counts()
    {
        _script.Enqueue(_ => [new AnswerPart(new AnswerDto { Content = "hello" }), new AnswerUsage(new UsageDto(7000, 0, 7000, new PromptDetailsDto(0), 50, 65536)), new AnswerEnd("stop")]);
        await _agent.RunAsync("first", default);
        Assert.Equal(65536, _agent.Model!.ContextLength);
        Says("Done.");
        await _agent.RunAsync("second", default);
        Assert.Equal(2, _requests.Count);
    }

    [Fact]
    public async Task A_request_the_server_finds_too_long_is_tried_again()
    {
        Says("hello");
        await _agent.RunAsync("first", default);
        _script.Enqueue(_ => throw new ServerException("context_length_exceeded", "too long"));
        Says("SUMMARY");
        Says("Done.");
        await _agent.RunAsync("second", default);
        Assert.Equal(["system", "user", "assistant", "user"], _requests[^1].Messages!.Select(m => m.Role!));
        Assert.Equal("second", LastMessage(_requests.Count - 1));
    }

    [Fact]
    public async Task Interrupting_leaves_a_conversation_that_can_go_on()
    {
        using var cancel = new CancellationTokenSource();
        _script.Enqueue(_ => [new AnswerPart(new AnswerDto { Content = "I will" }), new PressEscape(cancel), new AnswerPart(new AnswerDto { Content = " never say this" })]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _agent.RunAsync("go", cancel.Token));
        Assert.StartsWith("I will\n\n(interrupted", Conversation.TextOf(_agent.Conversation.Messages[^1]));

        using var again = new CancellationTokenSource(1000);
        Calls("run_command", """{"command": "sleep 20"}""");
        _decisions.Enqueue(Decision.Allow);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _agent.RunAsync("wait", again.Token));
        Assert.Equal("tool", _agent.Conversation.Messages[^1].Role);
    }

    void IAgentView.PromptRead(int done, int total) { }
    void IAgentView.Reasoning(string text) { }
    void IAgentView.Content(string text) { }
    void IAgentView.ToolWriting(string name, int characters) { }
    void IAgentView.ToolStarted(string id, string verb, string target, ToolKind kind, Diff? diff) { }
    void IAgentView.ToolOutput(string id, string text) { }
    void IAgentView.ToolFinished(string id, ToolResult result) => _results.Add(result);
    void IAgentView.AnswerFinished(UsageDto? usage) { }
    void IAgentView.TaskResult(string text) => _taskResults.Add(text);
    void IAgentView.Notice(string text) => _notices.Add(text);
    Task<Decision> IAgentView.AskAsync(string id, ToolKind kind, string target, CancellationToken token)
    {
        _asked.Add((target, kind));
        return Task.FromResult(_decisions.Dequeue());
    }
}
