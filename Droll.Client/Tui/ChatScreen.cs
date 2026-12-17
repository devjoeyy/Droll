using Droll.Client.Agents;
using Droll.Client.Configuration;
using Droll.Client.Connection;
using Droll.Client.Tools;
using Lantern.Tui;
using System.Diagnostics;

namespace Droll.Client.Tui;

public class ChatScreen : Screen
{
    private static readonly TimeSpan BellAfter = TimeSpan.FromSeconds(15);

    private readonly Workspace _workspace;
    private readonly FileHistory _history = new();
    private readonly ToolLimits _limits = new();
    private readonly CommandShell _commandShell = CommandShell.Find();
    private readonly ConversationStore _conversations;
    private readonly Agent _agent;
    private readonly AgentView _view;
    private readonly BackgroundTasks _tasks;

    private readonly Welcome _welcome;
    private readonly Transcript _transcript = new();
    private readonly Button _more = new("", $"fg-{Theme.Background} bg-{Theme.Accent} hover:bg-{Color.Mix(Theme.Accent, Theme.Text, 0.5)}") { MouseOnly = true };
    private readonly Prompt _prompt;
    private readonly IReadOnlyList<Command> _commands;

    private ServerClient? _server;
    private SavedServer? _savedServer;
    private List<ModelDto> _models = [];
    private List<string> _files = [];
    private long _filesTime;
    private string? _branch;
    private long _branchTime;

    private RunningWork? _running;
    private readonly Queue<string> _waiting = [];
    private string _note = "";

    private readonly BorderPanel _approvalBox = new("approval-box", $"border-rounded fg-border-{Theme.Accent}");

    private static readonly string ScreenStyle = $"""
        {Theme.Words} {Theme.Brand} {Theme.Gauges} project:w-bold light:fg-#ffe29a dark:fg-#c9783f waiting:fg-{Theme.Dim} waiting:w-italic
        ask:fg-{Theme.Dim} accept-edits:fg-{Theme.Good} plan:fg-{Theme.Cool}
        """;

    public ChatScreen(ClientShell shell) : base(shell, ScreenStyle)
    {
        _workspace = shell.Workspace;
        _conversations = new ConversationStore(shell.Store.DataDirectory);
        _view = new AgentView(shell, _transcript, _limits, isTyping: () => _prompt!.Text.Length > 0);
        var team = new AgentTeam(() => shell.Connections.Agents, AgentTeam.ChatOverNetwork, _workspace);
        _tasks = new BackgroundTasks(team, _limits) { OnResult = () => shell.Post(ContinueWithTaskResults) };
        IReadOnlyList<Tool> tools =
        [
            new ListFilesTool(_workspace, _limits), new SearchTool(_workspace, _limits), new ReadFileTool(_workspace, _limits),
            new EditFileTool(_workspace, _history), new WriteFileTool(_workspace, _history), new CommandTool(_workspace, _limits, _commandShell),
            new AskExpertTool(team, _limits), new StartTaskTool(team, _tasks),
        ];
        _agent = new Agent((request, token) => (_server ?? throw new ServerUnreachableException("There is no server.")).ChatAsync(request, token), tools, _history, _view)
        {
            Conversation = NewConversation(),
            Thinking = shell.Store.Current.Thinking,
            OnChanged = _conversations.Save,
            TakeTaskResults = _tasks.TakeResults,
        };
        _commands =
        [
            new("/new", "start a new conversation", _ => New()),
            new("/resume", "go back to an earlier conversation", _ => PickConversation()),
            new("/model", "choose a model", _ => PickModel()),
            new("/think", "let the model think before it answers, or not", _ => ToggleThinking()),
            new("/compact", "turn the conversation into a summary to make room", _ => Compact()),
            new("/undo", "take back the file changes of the last request", _ => Undo()),
            new("/copy", "copy the last answer", _ => CopyAnswer()),
            new("/init", "write AGENTS.md, what Droll should know about this project", _ => Init()),
            new("/servers", "add servers, and choose the models that help as agents", _ => Shell.ShowServers()),
            new("/signout", "sign this computer out of the server of the chat", _ => SignOut()),
            new("/help", "keys and commands", _ => Help()),
            new("/quit", "leave Droll", _ => Shell.Quit()),
        ];
        _more.Command = _transcript.ScrollToEnd;
        _prompt = new Prompt(_commands, Files, Submit, shell.Show);
        _welcome = new Welcome(Facts, example => _prompt.Text = example);
    }

    public override List<TuiComponent> VisibleChildren => [_transcript.IsEmpty ? _welcome : _transcript, _more, Box, Shell.Notice];
    public bool HasConversation => _agent.Conversation.Messages.Count > 0;
    private bool Busy => _running != null;

    private Conversation NewConversation() => new() { Workspace = _workspace.Root, System = SystemPrompt.Build(_workspace, _commandShell) };

    public bool IsConnectedTo(SavedServer server) => _savedServer != null && _savedServer.HasSameSessionAs(server);

    public void Connect(SavedServer server, ServerClient client, List<ModelDto> models)
    {
        _server?.Dispose();
        _server = client;
        _savedServer = server;
        UseModels(models);
        Task.Run(Shell.Connections.CheckAllAsync);
    }

    public void UseChosenModel() => UseModels(_models);

    private void UseModels(List<ModelDto> models)
    {
        _models = models;
        _agent.Model = Shell.Store.Current.ModelFrom(models);
        if (_agent.Model != null) _limits.FitContext(_agent.Model.ContextLength);
    }

    public async Task StopAsync()
    {
        _tasks.StopAll();
        _running?.Stop();
        _view.Approval?.Answer.TrySetCanceled();
        if (_running != null) await Task.WhenAny(_running.Completion, Task.Delay(TimeSpan.FromSeconds(5)));
        _server?.Dispose();
    }

    private void Submit(string text)
    {
        var parts = text.Split(' ', 2);
        var command = _commands.FirstOrDefault(c => c.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
        if (command != null)
        {
            if (Busy && command.Name is not ("/help" or "/copy" or "/quit")) Shell.Notify("Droll is still working. Esc stops it.", true);
            else command.Run(parts.Length > 1 ? parts[1] : "");
            return;
        }
        if (Busy)
        {
            _waiting.Enqueue(text);
            return;
        }
        Send(text);
    }

    private void Send(string text)
    {
        _transcript.Add(new UserBlock(text));
        _transcript.ScrollToEnd();
        var request = _note.Length > 0 ? $"{_note}\n\n{text}" : text;
        _note = "";
        Work("Waiting for the model", async token =>
        {
            var models = await _server!.GetModelsAsync(token);
            if (models.Count == 0) throw new ServerException("no_model", "The server has no model yet. Press 3 there to get one.");
            UseModels(models);
            await CheckConnectionsAsync();
            await _agent.RunAsync(request, token);
        });
    }

    private async Task CheckConnectionsAsync()
    {
        var check = Task.Run(Shell.Connections.CheckAllAsync);
        var hasUnknown = Shell.Connections.All.Any(c => c.State == ConnectionState.Unknown);
        if (hasUnknown) await check;
    }

    public void ContinueWithTaskResults()
    {
        var isOpen = Shell.Current == this;
        if (isOpen && !Busy && _tasks.HasResults) Work("Reading the result", _agent.ContinueAsync);
    }

    private void Work(string activity, Func<CancellationToken, Task> work)
    {
        _view.Begin(activity);
        _running = new RunningWork(work, problem => Shell.Post(() => Finish(problem)));
    }

    private void Finish(Exception? problem)
    {
        var time = _running!.Elapsed;
        var interrupted = _running.IsStopping;
        _running.Dispose();
        _running = null;
        _view.End();
        if (interrupted) _transcript.Add(new NoticeBlock("Interrupted. What should Droll do instead?"));
        else if (problem is SessionEndedException)
        {
            _transcript.Add(new NoticeBlock(problem.Message, true));
            Shell.ShowConnect(problem.Message);
        }
        else if (problem != null) _transcript.Add(new NoticeBlock(problem.Message, true));
        else if (_view.Steps > 0)
        {
            var changed = _history.ChangedFiles;
            _transcript.Add(new NoticeBlock($"{Format.Duration(time)} · {_view.Steps} step{(_view.Steps == 1 ? "" : "s")}" + (changed > 0 ? $" · {changed} file{(changed == 1 ? "" : "s")} changed, /undo takes that back" : "")));
        }
        if (time > BellAfter && !interrupted) Shell.Bell();

        if (problem != null || interrupted)
        {
            if (_waiting.Count > 0) _prompt.Text = string.Join('\n', [.. _waiting, .. _prompt.Text.Length > 0 ? [_prompt.Text] : Array.Empty<string>()]);
            _waiting.Clear();
        }
        else if (_waiting.TryDequeue(out var next)) Send(next);
        else ContinueWithTaskResults();
    }

    private bool Interrupt()
    {
        var tasks = _tasks.Running.Count;
        if (_running == null && tasks == 0) return false;
        _tasks.StopAll();
        if (tasks > 0) _transcript.Add(new NoticeBlock($"Stopped {tasks} background task{(tasks == 1 ? "" : "s")}."));
        if (_running == null) return true;
        _view.Activity = "Stopping";
        _running.Stop();
        return true;
    }

    private void New()
    {
        _tasks.Clear();
        _agent.Conversation = NewConversation();
        _view.Clear();
        _note = "";
    }

    public void ResumeLast()
    {
        var last = _conversations.List(_workspace.Root).FirstOrDefault();
        if (last != null) Resume(last);
        else Shell.Notify("There is no earlier conversation in this folder.");
    }

    private void PickConversation()
    {
        var all = _conversations.List(_workspace.Root).Where(c => c.Id != _agent.Conversation.Id).ToList();
        if (all.Count == 0) Shell.Notify("There is no earlier conversation in this folder.");
        else OpenPicker("Earlier conversations", [.. all.Select(c => new PickerItem(Cells.Clean(c.Title), $"{Ago(c.UpdatedAt)} · {c.Messages.Count} messages", () => Resume(c)))]);
    }

    private static string Ago(DateTimeOffset time)
    {
        var passed = DateTimeOffset.Now - time;
        return passed.TotalMinutes < 1 ? "just now" : $"{Format.Duration(passed)} ago";
    }

    private void Resume(Conversation conversation)
    {
        New();
        _agent.Conversation = conversation with { System = NewConversation().System };
        foreach (var message in conversation.Messages)
        {
            var text = Conversation.TextOf(message);
            if (!string.IsNullOrEmpty(message.ReasoningContent)) _transcript.Add(ReasoningBlock.Old(message.ReasoningContent));
            if (message.Role == "user" && BackgroundTasks.IsResult(text)) _transcript.Add(new TaskResultBlock(text));
            if (message.Role != "tool" && Agent.IsInternal(text)) continue;
            var summary = message.Role == "user" ? Agent.SummaryIn(text) : null;
            if (summary != null)
            {
                _transcript.Add(new NoticeBlock("What came before is only left as a summary:"));
                _transcript.Add(new AnswerBlock(summary));
            }
            else if (message.Role == "user") _transcript.Add(new UserBlock(text.Split("\n\n(Plan mode: ")[0]));
            else if (message.Role == "assistant" && text.Length > 0) _transcript.Add(new AnswerBlock(text));
            foreach (var call in message.ToolCalls ?? []) _view.AddTool(call.Id!, OldCall(call));
            var block = message.Role == "tool" ? _view.FindTool(message.ToolCallId ?? "") : null;
            if (block != null)
            {
                var failed = text.StartsWith("Error: ") || text.Contains("\n(exit code ") || text.StartsWith("(exit code ");
                block.Finish(new ToolResult(text, block.Kind == ToolKind.Execute ? failed ? "failed" : "done" : failed ? text.Split('\n')[0] : "", failed), live: false);
            }
        }
        _transcript.Add(new NoticeBlock($"This is from {Ago(conversation.UpdatedAt)}. The files may have changed since."));
        _transcript.ScrollToEnd();
    }

    private ToolBlock OldCall(ToolCallDto call)
    {
        try
        {
            var tool = _agent.FindTool(call.Function!.Name!);
            if (tool != null)
            {
                var (verb, target) = tool.Describe(ToolArguments.Parse(call.Function.Arguments!));
                return ToolBlock.For(verb, target, tool.Kind);
            }
        }
        catch (ToolException)
        {
        }
        return new ToolBlock(call.Function?.Name ?? "?", "", ToolKind.Read);
    }

    private void PickModel() => Work("Asking the server", async token =>
    {
        var models = await _server!.GetModelsAsync(token);
        Shell.Post(() =>
        {
            UseModels(models);
            if (models.Count == 0) Shell.Notify("The server has no model yet. Press 3 there to get one.", true);
            else OpenPicker("Models", [.. models.Select(m => new PickerItem($"{(m.Id == _agent.Model?.Id ? "●" : " ")} {m.Id}",
                $"{Format.Bytes(m.SizeBytes)} · {Format.Count(m.ContextLength)} context{(m.Thinking ? " · thinks" : "")}{(m.Loaded ? " · loaded" : "")}{(m.Default ? " · default" : "")}", () =>
                {
                    Shell.Store.Update(s => s.WithModel(m));
                    UseChosenModel();
                    Shell.Notify($"Droll now uses {m.Id}.");
                }))], Math.Max(0, models.FindIndex(m => m.Id == _agent.Model?.Id)));
        });
    });

    private void ToggleThinking()
    {
        _agent.Thinking = !_agent.Thinking;
        Shell.Store.Update(s => s with { Thinking = _agent.Thinking });
        Shell.Notify(_agent.Thinking ? "The model thinks before it answers: better, but slower." : "The model answers right away: faster, but less careful.");
    }

    private void Compact()
    {
        if (_agent.Conversation.Messages.Count < 2) Shell.Notify("There is nothing to summarize yet.");
        else Work("Summarizing", _agent.CompactAsync);
    }

    private void Undo()
    {
        var (restored, skipped) = _history.Undo();
        string Names(List<string> files) => string.Join(", ", files.Select(_workspace.Relative));
        if (restored.Count == 0 && skipped.Count == 0)
        {
            Shell.Notify("There is nothing to take back. Changes made by commands are not covered.");
            return;
        }
        if (restored.Count > 0)
        {
            _transcript.Add(new NoticeBlock($"Took back the changes to {Names(restored)}"));
            _note = $"(I took back your last changes to these files: {Names(restored)})";
        }
        if (skipped.Count > 0) _transcript.Add(new NoticeBlock($"Left alone because they were changed since: {Names(skipped)}", true));
        _transcript.ScrollToEnd();
    }

    private void CopyAnswer()
    {
        var answer = _transcript.VisibleChildren.OfType<AnswerBlock>().LastOrDefault();
        if (answer == null) Shell.Notify("There is no answer yet.");
        else
        {
            Clipboard.SetText(answer.Text.Trim());
            Shell.Notify("The last answer was copied.");
        }
    }

    private void Init() => Send("Look at this project and write a file AGENTS.md in its top folder with what a coding agent has to know to work here: what it is, how it is organized, the commands to build, test and run it, and conventions you see in the code. Only write what you found, at most 60 lines. If the file exists, improve it.");

    private void SignOut() => Work("Signing out", async token =>
    {
        try
        {
            await _server!.SignOutAsync(token);
        }
        catch (Exception e) when (e is ServerUnreachableException or SessionEndedException or ServerException)
        {
        }
        Shell.Post(() =>
        {
            Shell.Store.Update(s => s with { Server = s.Server == null ? null : s.Server with { Token = "", Email = "" } });
            Shell.ShowConnect();
        });
    });

    private void Help()
    {
        _transcript.Add(new Markdown("help", Theme.Markdown)
        {
            Indent = 2,
            Text = $"""
            ## Droll

            Say what you want in your own words. Droll looks at the project, changes files and runs commands, and asks before it does anything that leaves a trace.

            | Key | |
            | --- | --- |
            | Enter | send, also while Droll works: then it comes next |
            | Shift+Enter, Ctrl+J | new line |
            | Esc | stop Droll and its background tasks |
            | Shift+Tab | ask before changes, accept edits, or only plan |
            | Ctrl+O | show everything: full output, diffs and thoughts |
            | Ctrl+T | thinking on or off |
            | PgUp, PgDn, Ctrl+Home, Ctrl+End | scroll |
            | ↑ ↓ | earlier messages |
            | Shift+arrows, Ctrl+A | select what you typed |
            | Ctrl+C, Ctrl+X, Ctrl+V | copy, cut and paste |
            | Ctrl+C twice | quit, when nothing is selected |

            The mouse works too{(Shell.MouseActive ? "" : ", if your terminal supports it")}: the wheel scrolls, and a click on the first line of a thought, a long diff or a command shows all of it. Drag over text to select it, or click twice for a word and three times for a line. Ctrl+C or the right button copies, and the right button pastes when nothing is selected.

            | Command | |
            | --- | --- |
            {string.Join('\n', _commands.Select(c => $"| {c.Name} | {c.Help} |"))}
            """
        });
        _transcript.ScrollToEnd();
    }

    public override bool OnInterrupt()
    {
        if (Interrupt()) return true;
        if (_prompt.Text.Length == 0) return false;
        _prompt.Text = "";
        return true;
    }

    public override void OnKeyPreview(KeyEvent e)
    {
        var control = e.Key.Modifiers == ConsoleModifiers.Control;
        switch (e.Key.Key)
        {
            case ConsoleKey.PageUp: _transcript.ScrollPage(-1); break;
            case ConsoleKey.PageDown: _transcript.ScrollPage(1); break;
            case ConsoleKey.Home when control: _transcript.ScrollToStart(); break;
            case ConsoleKey.End when control: _transcript.ScrollToEnd(); break;
            case ConsoleKey.O when control: _transcript.Expanded = !_transcript.Expanded; break;
            case ConsoleKey.UpArrow when e.Pasted: _transcript.ScrollBy(-1); break;
            case ConsoleKey.DownArrow when e.Pasted: _transcript.ScrollBy(1); break;
            default: return;
        }
        e.Handled = true;
    }

    public override void OnKeyPressed(KeyEvent e)
    {
        if (Asking) return;
        switch (e.Key)
        {
            case { Key: ConsoleKey.Tab, Modifiers: ConsoleModifiers.Shift }: _agent.Mode = (AgentMode)(((int)_agent.Mode + 1) % 3); break;
            case { Key: ConsoleKey.T, Modifiers: ConsoleModifiers.Control }: ToggleThinking(); break;
            case { Key: ConsoleKey.Escape }: Interrupt(); break;
            default: return;
        }
        e.Handled = true;
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        if (mouseEvent.Action != MouseAction.Wheel) return;
        _transcript.ScrollBy(mouseEvent.Wheel);
        mouseEvent.Handled = true;
    }

    private bool Asking => _view.Approval is { Answered: false };

    private TuiComponent Box
    {
        get
        {
            if (!Asking) return _prompt;
            _approvalBox.Title = _view.Approval!.Title;
            _approvalBox.Child = _view.Approval;
            return _approvalBox;
        }
    }

    private void OpenPicker(string title, List<PickerItem> items, int selected = 0) => Shell.Show(new Picker(title, items, selected));

    private IReadOnlyList<string> Files()
    {
        if (_filesTime == 0 || Stopwatch.GetElapsedTime(_filesTime).TotalSeconds > 10)
        {
            _filesTime = Stopwatch.GetTimestamp();
            Task.Run(async () =>
            {
                var files = await _workspace.ListFilesAsync(CancellationToken.None);
                Shell.Post(() =>
                {
                    var first = _files.Count == 0;
                    _files = files;
                    if (first) _prompt.UpdateSuggestions();
                });
            });
        }
        return _files;
    }

    private int WaitingRows => Math.Min(_waiting.Count, 3);
    private int RowsAboveBox => _tasks.Running.Count + WaitingRows;
    private int _boxTop;

    protected override void LayoutChildren(Rect area)
    {
        var box = Box;
        var boxHeight = Math.Min(box.MeasureHeight(area.Width), area.Height / 2);
        _boxTop = area.Height - 1 - boxHeight;
        box.Layout(area with { Y = area.Y + _boxTop, Height = boxHeight });

        var end = _boxTop - 1 - RowsAboveBox;
        if (_transcript.IsEmpty) _welcome.Layout(area with { Y = area.Y + 1, Height = end - 1 });
        else _transcript.Layout(area with { Y = area.Y + 2, Height = end - 2 });
        if (!_transcript.IsEmpty && _transcript.RowsBelow > 0)
        {
            _more.Text = $" ↓ {_transcript.RowsBelow} more · Ctrl+End ";
            _more.Layout(new Rect(area.X + area.Width - _more.Text.Length - 2, area.Y + end - 1, _more.Text.Length, 1));
        }
        if (Shell.Notice.Visible) Shell.Notice.Layout(new Rect(area.X + 1, area.Y + area.Height - 1, UsageStart(area.Width) - 2, 1));
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        DrawHeader(surface);
        DrawStatus(surface, surface.Height - 1);

        var (width, waiting) = (surface.Width, WaitingRows);
        var tasks = _tasks.Running;
        var activityRow = _boxTop - 1 - waiting - tasks.Count;
        if (_running != null && !Asking)
        {
            var x = surface.DrawText(1, activityRow, $"{Activity.Spinner()} ", "mark");
            x = Activity.Shine(surface, x, activityRow, Cells.Clip(_view.Activity, width - 34) + " …");
            surface.DrawText(x + 1, activityRow, $"{Format.Duration(_running.Elapsed)} · Esc stops", "detail");
        }
        for (var i = 0; i < tasks.Count; i++) DrawTask(surface, activityRow + 1 + i, tasks[i]);
        for (var i = 0; i < waiting; i++)
            surface.DrawText(1, _boxTop - waiting + i, Cells.Clip("next: " + Cells.Clean(_waiting.ElementAt(i)).ReplaceLineEndings(" "), width - 2), "waiting");
    }

    private void DrawTask(IDrawSurface surface, int y, BackgroundTask task)
    {
        var x = surface.DrawText(1, y, $"{Activity.Spinner()} ", "info");
        x = surface.DrawText(x, y, $"Task {task.Number} ", "info");
        var end = $" {Format.Duration(task.Elapsed)}{(Busy ? "" : " · Esc stops")} ";
        var step = Cells.Clean($"{task.Agent.Name} · {task.LastStep}").ReplaceLineEndings(" ");
        x = surface.DrawText(x, y, Cells.Clip(step, surface.Width - x - end.Length - 1), "hint");
        surface.DrawText(x, y, end, "detail");
    }

    private void DrawHeader(IDrawSurface surface)
    {
        if (_branchTime == 0 || Stopwatch.GetElapsedTime(_branchTime).TotalSeconds > 3)
        {
            _branchTime = Stopwatch.GetTimestamp();
            _branch = SystemPrompt.GitBranch(_workspace.Root);
        }
        var model = _agent.Model == null ? "no model" : _agent.Model.Id + (_agent.Model.Thinking && _agent.Thinking ? " · thinks" : "");
        model = Cells.Clip(model, surface.Width / 2);
        var x = surface.DrawText(1, 0, " ◆ droll ", "brand") + 1;
        x = surface.DrawText(x, 0, Cells.Clip(_workspace.Name, surface.Width / 4), "project") + 1;
        if (_branch != null) surface.DrawText(x, 0, Cells.Clip($"on {Cells.Clean(_branch)}", surface.Width - x - model.Length - 3), "hint");
        surface.DrawTextRight(0, model + " ", "info");
    }

    private const int GaugeWidth = 10;

    private double? UsedShare
    {
        get
        {
            var size = _agent.Model?.ContextLength ?? 0;
            if (size <= 0 || _agent.UsedTokens <= 0 || _agent.Conversation.Messages.Count == 0) return null;
            return (double)_agent.UsedTokens / size;
        }
    }

    private string UsageText
    {
        get
        {
            var share = UsedShare;
            var text = share != null ? $"{Math.Min(100, (int)(share * 100))}% of {Format.Count(_agent.Model!.ContextLength)}" : "";
            return _view.TokensPerSecond > 0 ? $"{_view.TokensPerSecond:0} tokens/s · {text}" : text;
        }
    }

    private int UsageStart(int width) => width - 1 - UsageText.Length - (UsedShare != null ? GaugeWidth + 1 : 0);

    private void DrawStatus(IDrawSurface surface, int y)
    {
        var start = UsageStart(surface.Width);
        surface.DrawTextRight(y, UsageText + " ", "hint");
        var share = UsedShare;
        if (share != null) surface.DrawGauge(start, y, GaugeWidth, share.Value, share > 0.75 ? "gauge-full gauge" : "gauge");
        if (Shell.Notice.IsShown) return;

        var (mode, specifier) = _agent.Mode switch
        {
            AgentMode.AcceptEdits => ("» edits without asking", "accept-edits"),
            AgentMode.Plan => ("◇ plan only, no changes", "plan"),
            _ => ("◆ asks before changes", "ask")
        };
        var x = surface.DrawText(1, y, mode, specifier);
        const string Hint = " (Shift+Tab)";
        if (x + Hint.Length < start) surface.DrawText(x, y, Hint, "detail");
    }

    private string AgentsText
    {
        get
        {
            var names = Shell.Connections.Agents.Select(a => a.Name).ToList();
            return names.Count > 0 ? string.Join(", ", names) : "none, /servers adds other computers that can help";
        }
    }

    private List<Fact> Facts()
    {
        var server = Shell.Store.Current.Server;
        var model = _agent.Model;
        return
        [
            new("Server", server != null ? $"{server.Name}, signed in as {server.Email}" : ""),
            model != null
                ? new Fact("Model", $"{model.Id}, {Format.Count(model.ContextLength)} tokens of context")
                : new Fact("Model", "none yet. Press 3 on the server to get one", "error"),
            new("Agents", AgentsText),
            new("Folder", _workspace.Root),
            new("Knows", SystemPrompt.Instructions(_workspace.Root)?.File ?? "nothing about this project, /init changes that"),
        ];
    }
}
