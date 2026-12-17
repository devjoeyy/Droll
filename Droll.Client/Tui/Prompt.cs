using System.Text.RegularExpressions;

namespace Droll.Client.Tui;

public record Command(string Name, string Help, Action<string> Run);

public partial class Prompt : TuiComponent
{
    private const int MaxRows = 8;
    private const int MaxSuggestions = 8;

    private record Suggestion(string Text, string Help, Action Accept);
    private static readonly Column<Suggestion> Name = new("", Column<Suggestion>.Fit, s => s.Text);
    private static readonly Column<Suggestion> Help = new("", 0, s => s.Help, _ => "hint");
    private static readonly Column<Suggestion> File = new("", 0, s => s.Text);

    private readonly TextBox _box = new("prompt", Theme.Input) { Placeholder = "What should we build? / for commands, @ for files" };
    private readonly BorderPanel _border;
    private readonly IReadOnlyList<Command> _commands;
    private readonly Func<IReadOnlyList<string>> _files;
    private readonly Action<string> _onSubmit;
    private readonly List<string> _history = [];
    private readonly Action<Popup> _show;
    private readonly Popup _menu;
    private ChoiceList<Suggestion>? _suggestions;
    private int _historyIndex;
    private string _draft = "";

    public Prompt(IReadOnlyList<Command> commands, Func<IReadOnlyList<string>> files, Action<string> onSubmit, Action<Popup> show)
    {
        _commands = commands;
        _files = files;
        _onSubmit = onSubmit;
        _show = show;
        _border = new BorderPanel("prompt-border", Theme.Border) { Child = _box };
        _menu = new Popup(_border) { Above = true };
        _box.OnSubmitted = _ => Submit();
        _box.OnChanged = UpdateSuggestions;
    }

    public string Text
    {
        get => _box.Text;
        set
        {
            _box.Text = value;
            UpdateSuggestions();
        }
    }

    [GeneratedRegex(@"(?:^|\s)@([^\s@]*)$")]
    private static partial Regex Mention { get; }

    public override int MeasureHeight(int width) => 2 + Math.Min(MaxRows, _box.MeasureHeight(width - 2));

    public override List<TuiComponent> VisibleChildren => [_border];

    private void Show(IReadOnlyList<Suggestion> suggestions, params Column<Suggestion>[] columns)
    {
        if (suggestions.Count == 0)
        {
            _menu.Close();
            return;
        }
        _menu.Child = _suggestions = new ChoiceList<Suggestion>("suggestions", Theme.Menu, () => suggestions, s => s, columns)
        {
            MouseOnly = true, OnEnter = Accept,
        };
        _suggestions.Update(0);
        _show(_menu);
    }

    private void Accept(Suggestion suggestion)
    {
        var command = _box.Text.StartsWith('/');
        suggestion.Accept();
        if (command) Submit();
    }

    public override void OnKeyPreview(KeyEvent e)
    {
        var key = e.Key;
        if (key.KeyChar == '\n' || (key.Key == ConsoleKey.J && key.Modifiers == ConsoleModifiers.Control)) _box.Insert("\n");
        else if (!_menu.IsOpen || _suggestions == null || e.Pasted) return;
        else if (key.Key is ConsoleKey.UpArrow or ConsoleKey.DownArrow || key is { Key: ConsoleKey.Enter, Modifiers: 0 }) _suggestions.OnFocusedKeyPressed(e);
        else if (key.Key == ConsoleKey.Escape) _menu.Close();
        else if (key is { Key: ConsoleKey.Tab, Modifiers: 0 }) _suggestions.Selected?.Accept();
        else return;
        e.Handled = true;
    }

    public override void OnKeyPressed(KeyEvent e)
    {
        if (e.Key.Key is not (ConsoleKey.UpArrow or ConsoleKey.DownArrow)) return;
        Recall(e.Key.Key == ConsoleKey.UpArrow ? -1 : 1);
        e.Handled = true;
    }

    private void Recall(int direction)
    {
        var index = _historyIndex + direction;
        if (index < 0 || index > _history.Count) return;
        if (_historyIndex == _history.Count) _draft = _box.Text;
        _historyIndex = index;
        _box.Text = index == _history.Count ? _draft : _history[index];
        _menu.Close();
    }

    private void Submit()
    {
        var text = _box.Text.Trim();
        if (text.Length == 0) return;
        if (_history.Count == 0 || _history[^1] != text) _history.Add(text);
        _historyIndex = _history.Count;
        _draft = "";
        _menu.Close();
        _box.Text = "";
        _onSubmit(text);
    }

    public void UpdateSuggestions()
    {
        var text = _box.Text;
        var mention = Mention.Match(text);
        if (text.StartsWith('/') && !text.Any(char.IsWhiteSpace))
        {
            Show([.. _commands.Where(c => c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)).Select(c => new Suggestion(c.Name, c.Help, () =>
            {
                _box.Text = c.Name;
                _menu.Close();
            }))], Name, Help);
        }
        else if (mention.Success)
        {
            var typed = mention.Groups[1].Value.Replace('\\', '/');
            Show([.. _files().Where(f => f.Contains(typed, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => !Path.GetFileName(f).StartsWith(typed, StringComparison.OrdinalIgnoreCase)).ThenBy(f => !Path.GetFileName(f).Contains(typed, StringComparison.OrdinalIgnoreCase)).ThenBy(f => f.Length)
                .Take(MaxSuggestions).Select(f => new Suggestion(f, "", () =>
                {
                    _box.Text = text[..mention.Groups[1].Index] + f + " ";
                    _menu.Close();
                }))], File);
        }
        else _menu.Close();
    }
}
