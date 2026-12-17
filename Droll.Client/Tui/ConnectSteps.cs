using Droll.Client.Configuration;
using Droll.Client.Connection;

namespace Droll.Client.Tui;

public class StepText(int width)
{
    public List<TextLine> Lines { get; } = [];

    public void Add(string text, string specifier = "") => Lines.AddRange(TextLayout.Wrap([new TextSpan(Cells.Clean(text), specifier)], width));

    public void Space() => Lines.Add(TextLine.Empty);

    public void Keys(string keys)
    {
        Space();
        Add(keys, "hint");
    }

    public void Fingerprint(string fingerprint, string specifier)
    {
        const int GroupLength = 4;
        const int GroupsPerLine = 8;
        foreach (var groups in fingerprint.Chunk(GroupLength).Select(c => new string(c)).Chunk(GroupsPerLine))
            Lines.Add(new TextLine([TextSpan.Decor("  "), new TextSpan(string.Join(' ', groups), $"{specifier} strong")]));
    }
}

public abstract class ConnectStep : StackPanel
{
    protected static readonly string TextStyle = $"{Theme.Words} strong:w-bold";
    private readonly Action _onEscape;

    protected ConnectStep(Action onEscape)
    {
        _onEscape = onEscape;
        VisibleChildren.Add(new TextView(Render, TextStyle) { AutoHeight = true });
    }

    public string Problem { get; set; } = "";
    public virtual bool IsWorking => false;

    protected abstract void Write(StepText text);
    protected virtual bool TryUse(KeyEvent keyEvent) => false;

    private List<TextLine> Render(int width)
    {
        var text = new StepText(width);
        Write(text);
        if (Problem.Length > 0)
        {
            text.Space();
            text.Add("× " + Problem, "error");
        }
        return text.Lines;
    }

    public override void OnKeyPressed(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key == ConsoleKey.Escape) _onEscape();
        else if (!TryUse(keyEvent)) return;
        keyEvent.Handled = true;
    }
}

public class AddressStep : ConnectStep
{
    private readonly SingleLineTextBox _address = new("address", Theme.Editor);
    private readonly Action<Uri> _onSubmitted;

    public AddressStep(string address, Action<Uri> onSubmitted, Action onEscape) : base(onEscape)
    {
        _onSubmitted = onSubmitted;
        _address.Text = address;
        _address.OnSubmitted = Submit;
        _address.OnChanged = () => Problem = "";
        var mark = new TextView(_ => [TextLine.Decor(" ❯ ", "mark")], Theme.Words) { AutoWidth = true };
        var input = new StackPanel("", $"bg-{Theme.Selected}") { Orientation = Orientation.Horizontal, AutoHeight = true, VisibleChildren = { mark, _address } };
        VisibleChildren.InsertRange(0, [new TextView(Question, TextStyle) { AutoHeight = true }, input]);
    }

    private static List<TextLine> Question(int width)
    {
        var text = new StepText(width);
        text.Add("Where is your Droll server?", "title");
        text.Add("Enter localhost for this computer, or the IP from the server's Home page.", "hint");
        text.Space();
        return text.Lines;
    }

    protected override void Write(StepText text) => text.Keys("Enter connect · Esc back");

    private void Submit(string text)
    {
        if (ServerAddress.TryParse(text, out var address, out var problem)) _onSubmitted(address);
        else Problem = problem;
    }
}

public class StartStep : AddressStep
{
    public StartStep(string address, Action<Uri> onSubmitted, Action onConfigure, Action onQuit) : base(address, onSubmitted, onQuit)
    {
        var configure = new Button("configure", Theme.FlatButton) { Text = " Configure servers and agents ", AutoWidth = true, Command = onConfigure };
        VisibleChildren.AddRange(
        [
            new TextView(Separator, TextStyle) { AutoHeight = true },
            new StackPanel { Orientation = Orientation.Horizontal, AutoHeight = true, VisibleChildren = { configure } },
        ]);
    }

    protected override void Write(StepText text) => text.Keys("Enter connect and start chatting · Esc quit");

    private static List<TextLine> Separator(int width)
    {
        const string Word = " or ";
        var left = new string('─', (width - Word.Length) / 2);
        var right = new string('─', width - Word.Length - left.Length);
        return [TextLine.Empty, new TextLine([TextSpan.Decor(left, "detail"), TextSpan.Decor(Word, "hint"), TextSpan.Decor(right, "detail")]), TextLine.Empty];
    }
}

public class BusyStep(string what, Action onBack) : ConnectStep(onBack)
{
    public override bool IsWorking => true;

    protected override void Write(StepText text)
    {
        text.Add($"{Activity.Spinner()} {what} …", "info");
        text.Keys("Esc back");
    }
}

public class TrustStep(SavedServer server, Action onTrusted, Action onBack) : ConnectStep(onBack)
{
    protected override void Write(StepText text)
    {
        text.Add($"Found {server.Name}", "title");
        text.Add("The first time, make sure it is really yours. Press 4 on the server and compare the fingerprint:");
        text.Space();
        text.Fingerprint(server.Fingerprint, "warning");
        text.Space();
        text.Add("Droll remembers it and talks to nobody else from then on.", "hint");
        text.Keys("Enter it is the same · Esc it is different");
    }

    protected override bool TryUse(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key != ConsoleKey.Enter || keyEvent.Pasted) return false;
        onTrusted();
        return true;
    }
}

public class ChangedStep(SavedServer server, string expectedFingerprint, Action onCompare, Action onBack) : ConnectStep(onBack)
{
    protected override void Write(StepText text)
    {
        text.Add($"{server.Name} is not who it was before", "error strong");
        text.Add("Its certificate changed. That happens when the server was installed again, or when somebody sits between you and it. Nothing was sent.");
        text.Space();
        text.Add("Before", "hint");
        text.Fingerprint(expectedFingerprint, "hint");
        text.Add("Now", "hint");
        text.Fingerprint(server.Fingerprint, "error");
        text.Keys("N compare the new one with the server · Esc back");
    }

    protected override bool TryUse(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key != ConsoleKey.N) return false;
        onCompare();
        return true;
    }
}

public class SignInStep(SavedServer server, Action onSignIn, Action onBack) : ConnectStep(onBack)
{
    protected override void Write(StepText text)
    {
        text.Add($"Sign in to {server.Name}", "title");
        text.Add("Your browser opens GitHub. Droll only gets to see your email address.", "hint");
        text.Keys("Enter open GitHub · Esc another server");
    }

    protected override bool TryUse(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key != ConsoleKey.Enter) return false;
        onSignIn();
        return true;
    }
}

public class BrowserStep(Uri address, Action onOpen, Action onCopy, Action onCancel) : ConnectStep(onCancel)
{
    public override bool IsWorking => true;

    protected override void Write(StepText text)
    {
        text.Add($"{Activity.Spinner()} Waiting for GitHub in your browser …", "info");
        text.Space();
        text.Add(address.AbsoluteUri, "detail");
        text.Keys("O open it again · C copy the address · Esc cancel");
    }

    protected override bool TryUse(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key == ConsoleKey.O) onOpen();
        else if (keyEvent.Key.Key == ConsoleKey.C) onCopy();
        else return false;
        return true;
    }
}
