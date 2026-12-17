using Droll.Client.Agents;
using Droll.Client.Tools;
using System.Diagnostics;

namespace Droll.Client.Tui;

public class Approval : TuiComponent
{
    private record Choice(int Number, string Text, Decision Decision);

    private readonly ToolKind _kind;
    private readonly ToolBlock? _block;
    private readonly Choice[] _choices;
    private readonly ChoiceList<Choice> _list;
    private readonly TimeSpan _quiet;
    private readonly long _shown = Stopwatch.GetTimestamp();
    private long _lastKey = Stopwatch.GetTimestamp();
    private bool _ready;

    public Approval(ToolKind kind, ToolBlock? block, TaskCompletionSource<Decision> answer, bool typing) : base("approval", Theme.Words)
    {
        (_kind, _block, Answer) = (kind, block, answer);
        _quiet = TimeSpan.FromMilliseconds(typing ? 900 : 350);
        _choices =
        [
            new(1, "Yes", Decision.Allow),
            new(2, kind == ToolKind.Edit ? "Yes, and do not ask again before edits" : "Yes, and always allow exactly this command until Droll is closed", Decision.AllowAlways),
            new(3, "No, I will say what to do instead", Decision.Deny),
        ];
        _list = new ChoiceList<Choice>("choices", Theme.Choices, () => _choices, c => c.Number, new Column<Choice>("", 0, c => $"{(c == _list!.Selected ? "❯" : " ")} {c.Number} {c.Text}"))
        {
            OnEnter = Choose,
        };
    }

    public string Title => _kind == ToolKind.Edit ? "May Droll change this file?" : "May Droll run this command?";
    public TaskCompletionSource<Decision> Answer { get; }
    public bool Answered => Answer.Task.IsCompleted;
    public override int MeasureHeight(int width) => _choices.Length + 1;
    public override List<TuiComponent> VisibleChildren => [_list];

    private void Choose(Choice choice)
    {
        if (Stopwatch.GetElapsedTime(_shown) > _quiet) Answer.TrySetResult(choice.Decision);
    }

    public override void OnKeyPreview(KeyEvent e)
    {
        e.Handled = true;
        if (e.Key.Key == ConsoleKey.Escape)
        {
            Answer.TrySetResult(Decision.Deny);
            return;
        }
        if (!_ready)
        {
            _ready = Stopwatch.GetElapsedTime(_lastKey) > _quiet;
            _lastKey = Stopwatch.GetTimestamp();
            if (!_ready) return;
        }
        var choice = _choices.FirstOrDefault(c => c.Number == e.Key.KeyChar - '0');
        if (choice != null) Choose(choice);
        else e.Handled = false;
    }

    protected override void LayoutChildren(Rect area) => _list.Layout(area with { Y = area.Y + 1, Height = area.Height - 1 });

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var diff = _kind == ToolKind.Edit ? _block?.Diff : null;
        var what = diff != null ? $"{diff.Path}  +{diff.Added} −{diff.Removed}" : "It is shown above. It runs with your rights, outside of any sandbox.";
        surface.DrawText(1, 0, Cells.Clip(Cells.Clean(what), surface.Width - 2), "hint");
    }
}
