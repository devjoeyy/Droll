using Droll.Client.Agents;
using Droll.Client.Tools;

namespace Droll.Client.Tui;

public class AgentView(ClientShell shell, Transcript transcript, ToolLimits limits, Func<bool> isTyping) : IAgentView
{
    private const int WorthCounting = 200;
    private const string Consulting = "Consulting an expert";
    private readonly Dictionary<string, ToolBlock> _tools = [];
    private AnswerBlock? _answer;
    private ReasoningBlock? _reasoning;

    public string Activity { get; set; } = "";
    public int Steps { get; private set; }
    public double TokensPerSecond { get; private set; }
    public Approval? Approval { get; private set; }

    public void Begin(string activity)
    {
        Activity = activity;
        Steps = 0;
    }

    public void End()
    {
        EndAnswer();
        Approval = null;
    }

    public void Clear()
    {
        transcript.Clear();
        _tools.Clear();
    }

    public void AddTool(string id, ToolBlock block) => _tools[id] = transcript.Add(block);
    public ToolBlock? FindTool(string id) => _tools.GetValueOrDefault(id);

    private void EndReasoning()
    {
        _reasoning?.Finish();
        _reasoning = null;
    }

    private void EndAnswer()
    {
        EndReasoning();
        _answer = null;
    }

    void IAgentView.PromptRead(int done, int total) => shell.Post(() => Activity = done < total ? $"Reading {done * 100L / Math.Max(1, total)}%" : "Thinking");

    void IAgentView.Reasoning(string text) => shell.Post(() =>
    {
        Activity = "Thinking";
        (_reasoning ??= transcript.Add(new ReasoningBlock())).Append(text);
    });

    void IAgentView.Content(string text) => shell.Post(() =>
    {
        Activity = "Writing";
        EndReasoning();
        if (_answer == null && string.IsNullOrWhiteSpace(text)) return;
        (_answer ??= transcript.Add(new AnswerBlock())).Append(text);
    });

    void IAgentView.ToolWriting(string name, int characters) => shell.Post(() =>
    {
        EndReasoning();
        var what = name switch { "edit_file" => "Preparing an edit", "write_file" => "Writing a file", "run_command" => "Preparing a command", "ask_expert" => Consulting, "start_background_task" => "Preparing a background task", _ => "Looking around" };
        Activity = characters > WorthCounting ? $"{what} · {Format.Count(characters)} characters" : what;
    });

    void IAgentView.ToolStarted(string id, string verb, string target, ToolKind kind, Diff? diff) => shell.Post(() =>
    {
        EndAnswer();
        if (FindTool(id) == null)
        {
            Steps++;
            AddTool(id, ToolBlock.For(verb, target, kind));
        }
        _tools[id].Diff = diff;
        Activity = kind == ToolKind.Ask ? Consulting : $"{verb} {Cells.Clip(Cells.Clean(target).ReplaceLineEndings(" "), 50)}";
    });

    async Task<Decision> IAgentView.AskAsync(string id, ToolKind kind, string target, CancellationToken token)
    {
        var answer = new TaskCompletionSource<Decision>(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Post(() =>
        {
            if (token.IsCancellationRequested) return;
            var block = FindTool(id);
            Approval = new Approval(kind, block, answer, isTyping());
            if (block != null) block.State = ToolState.Asking;
            transcript.ScrollToEnd();
            shell.Bell();
        });
        await using var _ = token.Register(() => answer.TrySetCanceled(token));
        var decision = await answer.Task;
        shell.Post(() =>
        {
            var block = FindTool(id);
            if (decision != Decision.Deny && block != null) block.State = ToolState.Running;
        });
        return decision;
    }

    void IAgentView.ToolOutput(string id, string text) => shell.Post(() =>
    {
        var block = FindTool(id);
        if (block == null) return;
        if (block.State == ToolState.Checking) block.State = ToolState.Running;
        block.Append(text);
    });

    void IAgentView.ToolFinished(string id, ToolResult result) => shell.Post(() =>
    {
        FindTool(id)?.Finish(result);
        Activity = "Reading";
    });

    void IAgentView.AnswerFinished(UsageDto? usage) => shell.Post(() =>
    {
        EndAnswer();
        if (usage == null) return;
        TokensPerSecond = usage.TokensPerSecond;
        if (usage.ContextLength > 0) limits.FitContext(usage.ContextLength);
    });

    void IAgentView.TaskResult(string text) => shell.Post(() =>
    {
        EndAnswer();
        transcript.Add(new TaskResultBlock(text));
    });

    void IAgentView.Notice(string text) => shell.Post(() =>
    {
        EndAnswer();
        transcript.Add(new NoticeBlock(text));
    });
}
