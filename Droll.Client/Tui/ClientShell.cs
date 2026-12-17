using Droll.Client.Configuration;
using Droll.Client.Connection;
using Droll.Client.Tools;
using Lantern.Tui;
using System.Diagnostics;

namespace Droll.Client.Tui;

public abstract class Screen(ClientShell shell, string style) : TuiComponent("screen", style)
{
    protected ClientShell Shell { get; } = shell;
    public virtual bool OnInterrupt() => false;
}

public class ClientShell : TuiComponent
{
    public const int MinimumWidth = 64;
    public const int MinimumHeight = 18;

    private readonly TuiApp _app;
    private long _lastInterrupt;

    public ClientShell(TuiApp app, ClientStore store, Workspace workspace)
    {
        _app = app;
        Store = store;
        Workspace = workspace;
        Connections = new ServerConnections(store);
        Chat = new ChatScreen(this);
        Current = new ConnectScreen(this);
        app.OnCopied = _ => Notify("Copied.");
    }

    public ClientStore Store { get; }
    public Workspace Workspace { get; }
    public ServerConnections Connections { get; }
    public ChatScreen Chat { get; }
    public Screen Current { get; private set; }

    public override List<TuiComponent> VisibleChildren => [Current];

    public void ShowChat(SavedServer server, ServerClient client, List<ModelDto> models)
    {
        Chat.Connect(server, client, models);
        ShowChat();
    }

    public void ReturnToChat()
    {
        var server = Store.Current.Server;
        if (server == null || !Chat.IsConnectedTo(server))
        {
            ShowConnect();
            return;
        }
        Chat.UseChosenModel();
        ShowChat();
    }

    public void ShowChat()
    {
        Current = Chat;
        Chat.ContinueWithTaskResults();
    }

    public void ShowConnect(string problem = "") => Current = new ConnectScreen(this, problem);
    public void ShowServers() => Current = new ServersScreen(this);
    public void ShowAddServer() => Current = new AddServerScreen(this);
    public void ShowAddServer(SavedServer server) => Current = new AddServerScreen(this, server);

    public void Post(Action action) => _app.Post(action);

    public void Show(PopupBase popup) => _app.VisualTree.Show(popup);
    public void Focus(TuiComponent component) => _app.VisualTree.Focus(component);

    public Notice Notice { get; } = new("notice", Theme.Notice);
    public void Notify(string text, bool error = false) => Notice.Show(text, error);

    public void Bell() => Console.Out.Write('\a');
    public void Quit() => _app.Quit();
    public bool MouseActive => _app.MouseActive;

    public void OpenBrowser(Uri address)
    {
        if (!Browser.TryOpen(address)) Notify("The browser could not be opened. Press C to copy the address.", true);
    }

    public override void OnKeyPreview(KeyEvent keyEvent)
    {
        if (keyEvent.Key is not { Key: ConsoleKey.C, Modifiers: ConsoleModifiers.Control }) return;
        keyEvent.Handled = true;
        if (Current.OnInterrupt()) return;
        if (_lastInterrupt != 0 && Stopwatch.GetElapsedTime(_lastInterrupt).TotalSeconds < 2) Quit();
        _lastInterrupt = Stopwatch.GetTimestamp();
        Notify("Press Ctrl+C again to quit.");
    }
}
