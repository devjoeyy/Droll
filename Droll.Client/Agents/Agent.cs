using Droll.Client.Connection;
using Droll.Client.Tools;
using System.Text;

namespace Droll.Client.Agents;

public enum AgentMode
{
    Ask,
    AcceptEdits,
    Plan,
}

public enum Decision { Allow, AllowAlways, Deny }

public interface IAgentView
{
    void PromptRead(int done, int total);
    void Reasoning(string text);
    void Content(string text);
    void ToolWriting(string name, int characters);
    void ToolStarted(string id, string verb, string target, ToolKind kind, Diff? diff);
    Task<Decision> AskAsync(string id, ToolKind kind, string target, CancellationToken token);
    void ToolOutput(string id, string text);
    void ToolFinished(string id, ToolResult result);
    void AnswerFinished(UsageDto? usage);
    void TaskResult(string text);
    void Notice(string text);
}

public class Agent(Func<CompletionRequest, CancellationToken, IAsyncEnumerable<StreamEvent>> chat, IReadOnlyList<Tool> tools, FileHistory history, IAgentView view)
{
    private const int MaxRounds = 80;
    private const int MaxRepeats = 2;
    private const int MaxCutOff = 3;
    private const string NoAnswer = "(no answer)";
    private const string CutOff = "Your last tool call was cut off, so it did not run. It was too long or repeated the same lines again and again. Do it in smaller steps, and write a loop instead of repeated lines.";
    private const string GoOn = "Continue where you stopped.";
    private const string Silent = "You did not answer. Continue with the task, or say what you found out if you are done.";

    public static bool IsInternal(string text) => text is NoAnswer or CutOff or GoOn or Silent or KnowsSummary || BackgroundTasks.IsResult(text);

    private const string KnowsSummary = "I know where we are and continue from there.";
    private const string SummaryStart = "This is a summary of our conversation so far:\n\n";
    private const string RequestStart = "\n\nMy current request, word for word:\n";
    private const string RequestEnd = "\n\nContinue with it.";

    public static string? SummaryIn(string text) => text.StartsWith(SummaryStart) ? text[SummaryStart.Length..] : null;

    private static string? CurrentRequest(List<MessageDto> messages)
    {
        var text = messages.Where(m => m.Role == "user").Select(Conversation.TextOf).LastOrDefault(t => !IsInternal(t));
        if (text == null || SummaryIn(text) == null) return text;
        var start = text.LastIndexOf(RequestStart, StringComparison.Ordinal);
        return start < 0 || !text.EndsWith(RequestEnd) ? null : text[(start + RequestStart.Length)..^RequestEnd.Length];
    }
    private const double CompactAt = 0.78;
    private const int SummaryTokens = 1500;
    private const string Interrupted = "(interrupted by the user)";
    private const string SummaryRequest = """
        Summarize our conversation so you can continue the work with nothing but the summary. Write down:
        - what the user wants, including every wish about how to do it
        - which files matter, what is in them and what was changed so far, with exact names and paths
        - commands that were run and what came out
        - what is left to do, and the next step
        Leave out what no longer matters. Answer with the summary only.
        """;

    private readonly HashSet<string> _allowedCommands = [];
    private int _unseenChars;

    public required Conversation Conversation { get; set; }
    public ModelDto? Model { get; set; }
    public bool Thinking { get; set; } = true;
    public AgentMode Mode { get; set; }
    public Action<Conversation>? OnChanged { get; init; }
    public Func<IReadOnlyList<string>> TakeTaskResults { get; init; } = () => [];

    public string? FinalAnswer
    {
        get
        {
            var last = Conversation.Messages.LastOrDefault();
            if (last is not { Role: "assistant", ToolCalls: null }) return null;
            var text = Conversation.TextOf(last);
            return IsInternal(text) ? null : text;
        }
    }

    private List<ToolDto> AvailableTools => [.. tools.Where(t => t.IsAvailable).Select(t => t.ToDto())];

    private int ContextLength => Model?.ContextLength > 0 ? Model.ContextLength : 16384;
    public int UsedTokens => Conversation.Tokens + _unseenChars / 3;

    public Tool? FindTool(string name) => tools.FirstOrDefault(t => t.Name == name);

    public async Task RunAsync(string request, CancellationToken token)
    {
        history.BeginRequest();
        if (Conversation.Title.Length == 0)
        {
            var title = request.ReplaceLineEndings(" ").Trim();
            Conversation.Title = title.Length > 80 ? title[..80] : title;
        }
        if (Mode == AgentMode.Plan) request += "\n\n(Plan mode: look at the project and describe what you would do. Do not change anything.)";
        Add(Conversation.User(request));
        await WorkAsync(token);
    }

    public async Task ContinueAsync(CancellationToken token)
    {
        history.BeginRequest();
        await WorkAsync(token);
    }

    private async Task WorkAsync(CancellationToken token)
    {
        var (lastCall, repeats, cutOff, nudged) = ("", 0, 0, false);
        for (var round = 0; round < MaxRounds; round++)
        {
            AddTaskResults();
            if (UsedTokens > ContextLength * CompactAt) await CompactAsync(token);
            var (answer, reason) = await AnswerAsync(token);

            var calls = answer.ToolCalls ?? [];
            var complete = calls.Where(c => IsJson(c.Function!.Arguments!)).ToList();
            if (complete.Count < calls.Count) answer = answer with { ToolCalls = complete.Count > 0 ? complete : null };
            if (answer.ToolCalls == null && Conversation.TextOf(answer).Length == 0) answer = answer with { Content = Conversation.Assistant(NoAnswer).Content };
            Add(answer);

            if (complete.Count > 0)
            {
                var signature = string.Join('\n', complete.Select(c => c.Function!.Name + c.Function.Arguments));
                repeats = signature == lastCall ? repeats + 1 : 0;
                lastCall = signature;
                if (!await RunToolsAsync(complete, repeats >= MaxRepeats, token)) return;
                if (complete.Count == calls.Count)
                {
                    cutOff = 0;
                    continue;
                }
            }
            if (complete.Count < calls.Count)
            {
                Add(Conversation.User(CutOff));
                if (++cutOff >= MaxCutOff)
                {
                    view.Notice($"The model got stuck {MaxCutOff} times in a row. Try other words, smaller steps or a larger model.");
                    return;
                }
                if (UsedTokens < ContextLength * CompactAt) view.Notice("The answer got too long or went in circles, the model tries again in smaller steps.");
                continue;
            }
            if (reason == "length")
            {
                if (UsedTokens < ContextLength * CompactAt)
                {
                    view.Notice("The answer was cut off, because it got too long or went in circles. Say \"continue\" to get the rest.");
                    return;
                }
                Add(Conversation.User(GoOn));
                continue;
            }
            if (Conversation.TextOf(answer) != NoAnswer || nudged) return;
            nudged = true;
            Add(Conversation.User(Silent));
        }
        view.Notice($"Stopped after {MaxRounds} rounds. Say \"continue\" to go on.");
    }

    private void AddTaskResults()
    {
        foreach (var result in TakeTaskResults())
        {
            view.TaskResult(result);
            Add(Conversation.User(result));
        }
    }

    private static bool IsJson(string text)
    {
        try
        {
            ToolArguments.Parse(text);
            return true;
        }
        catch (ToolException)
        {
            return false;
        }
    }

    private async Task<(MessageDto Answer, string Reason)> AnswerAsync(CancellationToken token)
    {
        try
        {
            return await AnswerOnceAsync(token);
        }
        catch (ServerException e) when (e.Code == "context_length_exceeded")
        {
            await CompactAsync(token);
            return await AnswerOnceAsync(token);
        }
    }

    private async Task<(MessageDto Answer, string Reason)> AnswerOnceAsync(CancellationToken token)
    {
        var (content, reasoning, reason) = (new StringBuilder(), new StringBuilder(), "stop");
        var calls = new List<(string Id, string Name, StringBuilder Arguments)>();
        UsageDto? usage = null;
        var request = new CompletionRequest
        {
            Model = Model?.Id,
            Messages = [new MessageDto { Role = "system", Content = Conversation.User(Conversation.System).Content }, .. Conversation.Messages],
            Tools = AvailableTools,
            ReasoningEffort = Thinking ? "medium" : "none",
        };
        try
        {
            await foreach (var e in chat(request, token))
            {
                switch (e)
                {
                    case PromptRead p: view.PromptRead(p.Done, p.Total); break;
                    case AnswerEnd end: reason = end.Reason; break;
                    case AnswerUsage u: usage = u.Usage; break;
                    case AnswerPart part:
                        var delta = part.Delta;
                        if (!string.IsNullOrEmpty(delta.ReasoningContent))
                        {
                            reasoning.Append(delta.ReasoningContent);
                            view.Reasoning(delta.ReasoningContent);
                        }
                        if (!string.IsNullOrEmpty(delta.Content))
                        {
                            content.Append(delta.Content);
                            view.Content(delta.Content);
                        }
                        foreach (var call in delta.ToolCalls ?? [])
                        {
                            var name = call.Function?.Name;
                            if (name != null) calls.Add((call.Id ?? Guid.NewGuid().ToString("N"), name, new StringBuilder()));
                            if (calls.Count == 0) continue;
                            calls[^1].Arguments.Append(call.Function?.Arguments);
                            view.ToolWriting(calls[^1].Name, calls[^1].Arguments.Length);
                        }
                        break;
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ServerUnreachableException or ServerException)
        {
            if (content.Length > 0 || e is OperationCanceledException)
                Add(Message(content.Length > 0 ? $"{content}\n\n{Interrupted}" : Interrupted, []));
            view.AnswerFinished(null);
            throw;
        }
        view.AnswerFinished(usage);
        if (usage != null)
        {
            Conversation.Tokens = usage.TotalTokens;
            if (usage.ContextLength > 0 && Model != null && Model.Id == request.Model) Model = Model with { ContextLength = usage.ContextLength };
            _unseenChars = -content.Length - reasoning.Length - calls.Sum(c => c.Name.Length + c.Arguments.Length);
        }
        return (Message(content.ToString(), calls), reason);

        MessageDto Message(string text, List<(string Id, string Name, StringBuilder Arguments)> all) => new()
        {
            Role = "assistant",
            Content = text.Length > 0 || all.Count == 0 ? Conversation.Assistant(text).Content : null,
            ReasoningContent = reasoning.Length > 0 ? reasoning.ToString() : null,
            ToolCalls = all.Count == 0 ? null : [.. all.Select(c => new ToolCallDto(null, c.Id, "function", new FunctionCallDto(c.Name, c.Arguments.Length > 0 ? c.Arguments.ToString() : "{}")))],
        };
    }

    private async Task<bool> RunToolsAsync(List<ToolCallDto> calls, bool repeated, CancellationToken token)
    {
        var denied = false;
        for (var i = 0; i < calls.Count; i++)
        {
            var call = calls[i];
            var id = call.Id!;
            if (denied)
            {
                Add(Conversation.Tool(id, "Not done, because the user said no to the call before."));
                continue;
            }
            ToolResult result;
            var shown = false;
            try
            {
                var tool = FindTool(call.Function!.Name!) ?? throw new ToolException($"There is no tool called '{call.Function!.Name}'.");
                var arguments = ToolArguments.Parse(call.Function!.Arguments!);
                var (verb, target) = tool.Describe(arguments);
                view.ToolStarted(id, verb, target, tool.Kind, null);
                shown = true;
                if (repeated) throw new ToolException("You made exactly this call several times in a row and got the same result. Do something else, or tell the user what is in the way.");
                if (Mode == AgentMode.Plan && !tool.ChangesNothing) throw new ToolException("Plan mode: nothing can be changed and no command can run. Describe what you would do instead.");

                var plan = await tool.PlanAsync(arguments, token);
                if (plan.Diff != null) view.ToolStarted(id, verb, target, tool.Kind, plan.Diff);
                if (tool.ChangesNothing || await IsAllowedAsync(id, tool.Kind, target, token)) result = await plan.Run(text => view.ToolOutput(id, text), token);
                else
                {
                    denied = true;
                    result = new ToolResult("The user said no to this. Wait for what they want instead.", "you said no", true);
                }
            }
            catch (OperationCanceledException)
            {
                if (shown) view.ToolFinished(id, new ToolResult("", "interrupted", true));
                foreach (var open in calls.Skip(i)) Add(Conversation.Tool(open.Id!, Interrupted));
                throw;
            }
            catch (Exception e) when (e is ToolException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                result = new ToolResult($"Error: {e.Message}", e.Message.Split('\n')[0], true);
                if (!shown) view.ToolStarted(id, call.Function!.Name!, "", ToolKind.Read, null);
            }
            view.ToolFinished(id, result);
            Add(Conversation.Tool(id, result.Text));
        }
        return !denied;
    }

    private async Task<bool> IsAllowedAsync(string id, ToolKind kind, string target, CancellationToken token)
    {
        if (kind == ToolKind.Edit && Mode == AgentMode.AcceptEdits) return true;
        if (kind == ToolKind.Execute && _allowedCommands.Contains(target)) return true;
        var decision = await view.AskAsync(id, kind, target, token);
        if (decision == Decision.AllowAlways)
        {
            if (kind == ToolKind.Edit) Mode = AgentMode.AcceptEdits;
            else _allowedCommands.Add(target);
        }
        return decision != Decision.Deny;
    }

    public async Task CompactAsync(CancellationToken token)
    {
        var messages = Conversation.Messages;
        if (messages.Count < 2) throw new ServerException("context_length_exceeded", "There is not enough room for this request. Make it shorter, or raise the context of the model on the server.");
        view.Notice("Making room: the conversation so far becomes a summary.");

        var lastCalls = messages.FindLastIndex(m => m.Role == "assistant");
        var keepFrom = messages[^1].Role == "user" ? messages.Count - 1
            : messages[^1].Role == "tool" && messages.Skip(lastCalls).Sum(Length) / 3 < ContextLength / 4 ? lastCalls
            : messages.Count;
        var tail = messages.Skip(keepFrom).ToList();
        var old = messages.Take(keepFrom).ToList();
        if (old.Count == 0) return;

        string summary;
        try
        {
            summary = await SummarizeAsync(old, token);
        }
        catch (ServerException e) when (e.Code == "context_length_exceeded")
        {
            summary = await SummarizeAsync(Shrink(old), token);
        }

        var text = SummaryStart + summary;
        var working = messages[^1].Role == "tool" || IsInternal(Conversation.TextOf(messages[^1]));
        var request = working ? CurrentRequest(old) : null;
        if (request != null) text += RequestStart + request + RequestEnd;
        if (tail.Count > 0 && tail[0].Role == "user") Conversation.Messages = [Conversation.User(text), Conversation.Assistant(KnowsSummary), .. tail];
        else
        {
            Conversation.Messages = messages[^1].Role == "tool" ? [Conversation.User(text), .. tail] : [Conversation.User(text), Conversation.Assistant(KnowsSummary)];
        }
        Conversation.Tokens = 0;
        _unseenChars = Conversation.System.Length + AvailableTools.Sum(t => t.Function!.ToJsonString().Length) + Conversation.Messages.Sum(Length);
        OnChanged?.Invoke(Conversation);
    }

    private async Task<string> SummarizeAsync(List<MessageDto> messages, CancellationToken token)
    {
        var summary = new StringBuilder();
        var request = new CompletionRequest
        {
            Model = Model?.Id,
            Messages = [new MessageDto { Role = "system", Content = Conversation.User(Conversation.System).Content }, .. messages, Conversation.User(SummaryRequest)],
            ReasoningEffort = "none",
            MaxTokens = SummaryTokens,
        };
        await foreach (var e in chat(request, token))
        {
            if (e is PromptRead p) view.PromptRead(p.Done, p.Total);
            else if (e is AnswerPart part) summary.Append(part.Delta.Content);
        }
        return summary.Length > 0 ? summary.ToString().Trim() : throw new ServerException("no_summary", "The model did not write a summary. Start a new conversation with /new.");
    }

    private List<MessageDto> Shrink(List<MessageDto> messages)
    {
        var room = (long)(ContextLength * 0.6 * 3) - Conversation.System.Length - SummaryTokens * 3;
        var total = messages.Sum(m => (long)Length(m));
        return [.. messages.Select(m =>
        {
            if (total <= room || m.Role == "user" || Length(m) < 300) return m;
            total -= Length(m);
            var small = m.Role == "tool" ? Conversation.Tool(m.ToolCallId!, "(left out to save room)")
                : m with { ReasoningContent = null, ToolCalls = m.ToolCalls == null ? null : [.. m.ToolCalls.Select(c => c with { Function = new FunctionCallDto(c.Function!.Name, "{}") })] };
            total += Length(small);
            return small;
        })];
    }

    private static int Length(MessageDto m) => Conversation.TextOf(m).Length + (m.ReasoningContent?.Length ?? 0) + (m.ToolCalls?.Sum(c => (c.Function?.Name?.Length ?? 0) + (c.Function?.Arguments?.Length ?? 0)) ?? 0);

    private void Add(MessageDto message)
    {
        Conversation.Messages.Add(message);
        _unseenChars += Length(message);
        OnChanged?.Invoke(Conversation);
    }
}
