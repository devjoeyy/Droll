using Droll.Client.Tools;
using System.Diagnostics;
using System.Text;

namespace Droll.Client.Tui;

public record ToggleLine(IReadOnlyList<TextSpan> Spans) : TextLine(Spans)
{
    public static ToggleLine From(TextLine line) => new(line.Spans) { Continues = line.Continues, Decoration = line.Decoration };
    public static ToggleLine Hint(params TextSpan[] spans) => new(spans) { Decoration = true };
}

public abstract class Block(string style) : LineView("", $"{Theme.Words} hover:bg-{Theme.Hovered} {style}")
{
    private bool _expanded;

    public bool Expanded
    {
        get => _expanded;
        set
        {
            _expanded = value;
            Invalidate();
        }
    }

    protected virtual bool CanExpand => false;
    public override string StateSpecifier => States(Focused, hovered: false);
    public Action? OnClicked { get; set; }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var background = Style.GetText("hover").Background;
        if (Pointer != null && background != null && Toggles(Pointer.Value.Y)) surface.Fill(0, Pointer.Value.Y, surface.Width, 1, background.Value);
        base.Draw(deltaTicks, surface);
    }

    private bool Toggles(int row) => CanExpand && row >= 0 && row < Latest.Count && Latest[row] is ToggleLine;

    public override void OnMouse(MouseEvent mouseEvent)
    {
        if (mouseEvent is not { Action: MouseAction.Release, Button: MouseButton.Left, Dragged: false, Clicks: 1 } || !Toggles(mouseEvent.Y)) return;
        Expanded = !Expanded;
        OnClicked?.Invoke();
        mouseEvent.Handled = true;
    }
}

public class UserBlock(string text) : Block("bg-#1c2440 mark:w-bold")
{
    protected override IEnumerable<TextLine> Render(int width) =>
        TextLayout.Wrap([new TextSpan(Cells.Clean(text).TrimEnd())], width, [TextSpan.Decor("❯ ", "mark")], [new TextSpan("  ")]);
}

public class AnswerBlock : Markdown
{
    public AnswerBlock(string text = "") : base("", Theme.Markdown)
    {
        Indent = 2;
        Text = text;
    }
}

public class ReasoningBlock() : Block($"mark:fg-{Theme.Faint} heading:fg-{Theme.Dim} heading:w-italic thought:fg-{Theme.Faint} thought:w-italic")
{
    private const int LiveLines = 4;
    private static readonly TimeSpan WorthShowing = TimeSpan.FromSeconds(2);
    private readonly StringBuilder _text = new();
    private readonly long _start = Stopwatch.GetTimestamp();
    private TimeSpan? _time;

    protected override bool CanExpand => true;

    public void Append(string text)
    {
        _text.Append(text);
        Invalidate();
    }

    public void Finish()
    {
        _time ??= Stopwatch.GetElapsedTime(_start);
        Invalidate();
    }

    public static ReasoningBlock Old(string text)
    {
        var block = new ReasoningBlock { _time = TimeSpan.Zero };
        block._text.Append(text);
        return block;
    }

    private string Heading
    {
        get
        {
            if (_time == null) return "Thinking";
            if (_time == TimeSpan.Zero) return "Thought";
            return $"Thought for {Format.Duration(_time.Value)}";
        }
    }

    protected override IEnumerable<TextLine> Render(int width)
    {
        var text = Cells.Clean(_text.ToString()).Trim();
        if (text.Length == 0 || (_time < WorthShowing && !Expanded)) yield break;
        yield return ToggleLine.Hint(new TextSpan("◇ ", "mark"), new TextSpan(Heading, "heading"));
        if (_time != null && !Expanded) yield break;
        var lines = TextLayout.Wrap([new TextSpan(text, "thought")], width, [new TextSpan("  ")]);
        foreach (var line in Expanded ? lines : lines.TakeLast(LiveLines)) yield return line;
    }
}

public class NoticeBlock(string text, bool error = false) : Block($"fg-{Theme.Dim}")
{
    public override string StateSpecifier => error ? "error" : base.StateSpecifier;

    protected override IEnumerable<TextLine> Render(int width) =>
        TextLayout.Wrap([new TextSpan(Cells.Clean(text))], width, [error ? TextSpan.Decor("× ") : TextSpan.Decor("· ", "mark")], [new TextSpan("  ")]);
}

public static class AgentAnswer
{
    private const int ShortAnswer = 8;

    public static IEnumerable<TextLine> Render(string text, int width, bool expanded)
    {
        TextSpan[] bar = [TextSpan.Decor("  │ ", "detail")];
        var lines = TextLayout.Wrap([new TextSpan(Cells.Clean(text).Trim(), "output")], width, bar, bar);
        var shown = expanded || lines.Count <= ShortAnswer + 1 ? lines.Count : ShortAnswer;
        foreach (var line in lines.Take(shown)) yield return line;
        if (shown < lines.Count) yield return ToggleLine.Hint(bar[0], new TextSpan($"… {lines.Count - shown} more lines, Ctrl+O shows them", "detail"));
    }
}

public class TaskResultBlock(string text) : Block($"heading:fg-{Theme.Cool} output:fg-{Theme.Dim}")
{
    protected override bool CanExpand => true;

    protected override IEnumerable<TextLine> Render(int width)
    {
        var parts = text.Split('\n', 2);
        var heading = Cells.Clean(parts[0]).Trim('(', ')');
        foreach (var line in TextLayout.Wrap([new TextSpan(heading, "heading")], width, [TextSpan.Decor("◇ ", "mark")], [new TextSpan("  ")])) yield return ToggleLine.From(line);
        foreach (var line in AgentAnswer.Render(parts[^1], width, Expanded)) yield return line;
    }
}

public enum ToolState { Checking, Asking, Running, Done, Failed }

public class ToolBlock(string verb, string target, ToolKind kind) : Block(ToolStyle)
{
    private static readonly string ToolStyle = $"""
        {Theme.Markdown} verb:w-bold output:fg-{Theme.Dim}
        checking:fg-{Theme.Cool} asking:fg-{Theme.Accent} running:fg-{Theme.Cool} done:fg-{Theme.Good} failed:fg-{Theme.Bad}
        added-line:bg-#15301f removed-line:bg-#3b1d25 margin:bg-{Theme.Background} added:w-bold removed:w-bold
        """;
    private const int ShortTarget = 3;
    private const int ShortDiff = 24;
    private const int ShortOutput = 6;
    private const int LongOutput = 400;
    private const int KeptOutput = 60_000;
    private readonly StringBuilder _output = new();
    private readonly long _start = Stopwatch.GetTimestamp();
    private string _summary = "";
    private TimeSpan _time;
    private ToolState _state = ToolState.Checking;
    private Diff? _diff;

    protected override bool CanExpand
    {
        get
        {
            var hasOutput = _output.Length > 0;
            var hidesDiff = _diff != null && (_diff.Lines.Count > ShortDiff || _state == ToolState.Failed);
            var hidesTarget = target.AsSpan().TrimEnd().Count('\n') >= ShortTarget;
            return hasOutput || hidesDiff || hidesTarget;
        }
    }

    public static ToolBlock For(string verb, string target, ToolKind kind) => kind == ToolKind.Ask ? new AskBlock(verb, target) : new ToolBlock(verb, target, kind);

    protected virtual bool ShowsOutput => kind == ToolKind.Execute && _state is not (ToolState.Checking or ToolState.Asking);
    private string StateName => _state.ToString().ToLowerInvariant();
    public ToolKind Kind => kind;
    public string Verb => verb;
    public string Target => target;
    public ToolState State { get => _state; set { _state = value; Invalidate(); } }
    public Diff? Diff { get => _diff; set { _diff = value; Invalidate(); } }

    public void Append(string text)
    {
        _output.Append(text);
        if (_output.Length > KeptOutput) _output.Remove(0, _output.Length - KeptOutput);
        Invalidate();
    }

    public virtual void Finish(ToolResult result, bool live = true)
    {
        _summary = Cells.Clean(result.Summary);
        if (live) _time = Stopwatch.GetElapsedTime(_start);
        if (kind == ToolKind.Execute && _output.Length == 0) _output.Append(result.Text);
        State = result.Failed ? ToolState.Failed : ToolState.Done;
    }

    protected override IEnumerable<TextLine> Render(int width)
    {
        var mark = _state switch { ToolState.Asking => "◆", ToolState.Done or ToolState.Failed => "●", _ => "○" };
        var open = Expanded || _state is ToolState.Asking or ToolState.Checking;
        var text = Cells.Clean(target).TrimEnd();
        var targetLines = text.Split('\n');
        if (!open && targetLines.Length > ShortTarget) text = string.Join('\n', targetLines.Take(ShortTarget)) + $"\n… {targetLines.Length - ShortTarget} more lines";
        List<TextSpan> title = [new TextSpan(text)];
        if (kind == ToolKind.Execute) title = [.. SyntaxHighlighter.Colorize(text.Split('\n'), "bash", MarkdownStyle.From(Style)).SelectMany((l, i) => i == 0 ? l : l.Prepend(new TextSpan("\n")))];
        if (_summary.Length > 0 && kind != ToolKind.Execute) title.Add(new TextSpan($"  {_summary}", _state == ToolState.Failed ? "failed" : "hint"));
        TextSpan[] first = [TextSpan.Decor(mark + " ", StateName), new TextSpan(verb + " ", "verb") { Decoration = kind == ToolKind.Execute }];
        foreach (var line in TextLayout.Wrap(title, width, first, [new TextSpan("  ")])) yield return ToggleLine.From(line);

        if (_diff != null && (_state != ToolState.Failed || Expanded))
            foreach (var line in RenderDiff(_diff, width, open)) yield return line;
        if (ShowsOutput)
            foreach (var line in RenderOutput(width)) yield return line;
    }

    protected virtual IEnumerable<TextLine> RenderOutput(int width)
    {
        var bar = TextSpan.Decor("  │ ", "detail");
        var output = Cells.Clean(LastFrames(_output.ToString())).Trim('\n');
        var rows = output.Length == 0 ? [] : output.Split('\n');
        var shown = rows.TakeLast(Expanded ? LongOutput : ShortOutput).ToArray();
        if (rows.Length > shown.Length) yield return ToggleLine.Hint(bar, new TextSpan($"… {rows.Length - shown.Length} lines before{(Expanded ? "" : ", Ctrl+O shows them")}", "detail"));
        foreach (var row in shown)
        {
            if (Expanded) foreach (var line in TextLayout.Wrap([new TextSpan(row, "output")], width, [bar])) yield return line;
            else yield return new TextLine([bar, TextSpan.Clip(row, width - 4, "output")]);
        }
        if (_state == ToolState.Running) yield break;
        yield return new TextLine([new TextSpan("  ╰ ", "detail"), new TextSpan(_summary, StateName), new TextSpan(_time.TotalSeconds >= 1 ? $" · {Format.Duration(_time)}" : "", "detail")]) { Decoration = true };
    }

    private static string LastFrames(string text) =>
        !text.Contains('\r') ? text : string.Join('\n', text.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l[(l.LastIndexOf('\r') + 1)..]));

    private IEnumerable<TextLine> RenderDiff(Diff diff, int width, bool open)
    {
        var numbers = Math.Max(3, diff.Lines.Count > 0 ? diff.Lines.Max(l => l.Number).ToString().Length : 0);
        var colored = SyntaxHighlighter.Colorize(diff.Lines.Select(l => Cells.Clean(l.Text)), SyntaxHighlighter.LanguageOf(diff.Path), MarkdownStyle.From(Style));
        var count = open ? diff.Lines.Count : Math.Min(ShortDiff, diff.Lines.Count);
        for (var i = 0; i < count; i++)
        {
            var line = diff.Lines[i];
            if (line.Kind == DiffKind.Gap)
            {
                yield return TextLine.Decor($"  {new string(' ', numbers)} ⋮", "detail");
                continue;
            }
            var (sign, specifier, row) = line.Kind switch
            {
                DiffKind.Added => ("+", "added", "added-line"),
                DiffKind.Removed => ("-", "removed", "removed-line"),
                _ => (" ", "", "")
            };
            var margin = TextSpan.Decor("  ", "margin");
            List<TextSpan> first = [margin, TextSpan.Decor($"{line.Number.ToString().PadLeft(numbers)} ", "detail"), TextSpan.Decor(sign + " ", specifier)];
            foreach (var part in TextLayout.Wrap(colored[i], width, first, [margin, new TextSpan(new string(' ', numbers + 3))], specifier: row)) yield return part;
        }
        if (count < diff.Lines.Count) yield return ToggleLine.Hint(new TextSpan($"  … {diff.Lines.Count - count} more lines, Ctrl+O shows them", "detail"));
    }
}

public class AskBlock(string verb, string target) : ToolBlock(verb, target, ToolKind.Ask)
{
    private string _answer = "";

    protected override bool CanExpand => true;
    protected override bool ShowsOutput => State != ToolState.Checking;
    private bool IsFinished => State is ToolState.Done or ToolState.Failed;

    public override void Finish(ToolResult result, bool live = true)
    {
        _answer = result.Text;
        base.Finish(result, live);
    }

    protected override IEnumerable<TextLine> RenderOutput(int width) => IsFinished ? AgentAnswer.Render(_answer, width, Expanded) : base.RenderOutput(width);
}
