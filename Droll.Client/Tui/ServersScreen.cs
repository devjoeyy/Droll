using Droll.Client.Configuration;
using Droll.Client.Connection;

namespace Droll.Client.Tui;

public class ServersScreen : Screen
{
    private static readonly TimeSpan LongestSignOut = TimeSpan.FromSeconds(5);
    private readonly Table<ServerConnection> _servers;
    private readonly Table<ModelDto> _models;
    private readonly BorderPanel _modelsPane;
    private readonly StackPanel _panes;
    private string _addressOfShownModels = "";

    public ServersScreen(ClientShell shell) : base(shell, $"{Theme.Words} {Theme.Brand}")
    {
        _servers = new Table<ServerConnection>("servers", Theme.Rows, () => shell.Connections.All, c => c.Server.Address,
            new("", 3, c => IsChatServer(c) ? "(●)" : "( )", c => IsChatServer(c) ? "ok" : "hint"),
            new("Server", 0, c => c.Server.Name),
            new("", Column<ServerConnection>.Fit, StateOf, SpecifierOf))
        {
            AutoHeight = true,
            Disabled = shell.Connections.All.Count == 0,
            OnEnter = ChatWith,
            OnKey = UseServerKey,
            Empty = "No servers yet.",
        };
        _models = new Table<ModelDto>("models", Theme.Rows, () => _servers.Selected?.Models ?? [], m => m.Id,
            new("Agent", 5, m => IsAgent(m) ? "[✓]" : "[ ]", m => IsAgent(m) ? "ok" : "hint"),
            new("Model", 0, m => m.Id),
            new("Context", Column<ModelDto>.Fit, m => Format.Count(m.ContextLength), _ => "hint", Right: true),
            new("Size", Column<ModelDto>.Fit, m => Format.Bytes(m.SizeBytes), _ => "hint", Right: true))
        {
            OnEnter = ToggleAgent,
            OnKey = UseModelKey,
        };
        _modelsPane = new BorderPanel("", Theme.ActiveBorder) { PWidth = 60, Child = _models };
        var serversPane = new BorderPanel("", Theme.ActiveBorder) { Title = "Servers", PWidth = 40, Child = ServersWithAddButton() };
        _panes = new StackPanel { Orientation = Orientation.Horizontal, VisibleChildren = { serversPane, Gap(), _modelsPane } };
        Check();
    }

    private StackPanel ServersWithAddButton()
    {
        var add = new Button("add", Theme.Button) { Text = " + Add a server ", AutoWidth = true, Command = Shell.ShowAddServer };
        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, AutoHeight = true, VisibleChildren = { Gap(), add } };
        return new StackPanel { VisibleChildren = { _servers, new Label { AutoHeight = true }, buttonRow } };
    }

    private static Label Gap() => new() { Text = " ", AutoWidth = true };

    public override List<TuiComponent> VisibleChildren => [_panes, Shell.Notice];

    private bool IsChatServer(ServerConnection connection) => Shell.Store.Current.IsChatServer(connection.Server);

    private static string StateOf(ServerConnection connection) => connection.State switch
    {
        ConnectionState.Ready => connection.Models.Count == 1 ? "1 model" : $"{connection.Models.Count} models",
        ConnectionState.SignedOut => "signed out",
        ConnectionState.Failed => "offline",
        _ => "checking …",
    };

    private static string SpecifierOf(ServerConnection connection) => connection.State switch
    {
        ConnectionState.Ready => "ok",
        ConnectionState.SignedOut => "warning",
        ConnectionState.Failed => "error",
        _ => "hint",
    };

    private bool IsAgent(ModelDto model) => _servers.Selected != null && Shell.Store.Current.IsAgent(_servers.Selected.Server, model.Id);

    private bool UseModelKey(ConsoleKeyInfo key, ModelDto model)
    {
        if (key.Key != ConsoleKey.Spacebar) return false;
        ToggleAgent(model);
        return true;
    }

    private void ToggleAgent(ModelDto model)
    {
        var server = _servers.Selected!.Server;
        var choices = new Dictionary<string, bool>(server.AgentChoices) { [model.Id] = !IsAgent(model) };
        Shell.Store.Update(s => s.WithServer(server with { AgentChoices = choices }));
    }

    private void ChatWith(ServerConnection connection)
    {
        if (!connection.Server.IsSignedIn || connection.State == ConnectionState.SignedOut)
        {
            SignIn(connection);
            return;
        }
        UseForChat(connection);
        Shell.ReturnToChat();
    }

    private void UseForChat(ServerConnection connection)
    {
        Shell.Store.Update(s => s.WithChatServer(connection.Server));
        var showsItsModels = connection.Server.Address == _addressOfShownModels;
        if (showsItsModels && _models.Selected != null) Shell.Store.Update(s => s.WithModel(_models.Selected));
    }

    private void SignIn(ServerConnection connection) => Shell.ShowAddServer(connection.Server);

    private bool UseServerKey(ConsoleKeyInfo key, ServerConnection connection)
    {
        if (key.Key == ConsoleKey.Spacebar) UseForChat(connection);
        else if (key.Key == ConsoleKey.S) SignIn(connection);
        else if (key.Key == ConsoleKey.Delete) AskToRemove(connection.Server);
        else return false;
        return true;
    }

    private void AskToRemove(SavedServer server)
    {
        if (Shell.Store.Current.IsChatServer(server))
        {
            Shell.Notify("You chat with this server. Press Space on another one first.", true);
            return;
        }
        var dialog = new Dialog("Remove server", Theme.Dialog) { Child = new Label { Text = $"Droll forgets {server.Name} and signs this computer out there." }, ButtonStyle = Theme.Button };
        dialog.AddButton("Cancel");
        dialog.AddButton("Remove", () => Remove(server));
        Shell.Show(dialog);
    }

    private void Remove(SavedServer server)
    {
        Shell.Store.Update(s => s.WithoutServer(server));
        if (server.IsSignedIn) Task.Run(() => SignOutAsync(server));
    }

    private async Task SignOutAsync(SavedServer server)
    {
        using var client = ServerClient.For(server);
        using var limit = new CancellationTokenSource(LongestSignOut);
        try
        {
            await client.SignOutAsync(limit.Token);
        }
        catch (Exception e) when (e is ServerUnreachableException or SessionEndedException or ServerException or CertificateChangedException or OperationCanceledException)
        {
            Shell.Post(() => Shell.Notify($"{server.Name} could not be reached. Sign this computer out there, on the Devices page.", true));
        }
    }

    private void Check() => Task.Run(Shell.Connections.CheckAllAsync);

    public override void Update(int deltaTicks)
    {
        var selected = _servers.Selected;
        if (selected != null && selected.Server.Address != _addressOfShownModels) SelectChosenModel(selected);
        _modelsPane.Title = selected != null ? $"{selected.Server.Name} · {new Uri(selected.Server.Address).Authority}" : "Models";
        _models.Empty = selected?.State switch
        {
            null => "The models of a server show up here. Mark the ones that help in the chat as agents.",
            ConnectionState.Ready => "This server has no models yet. Press 3 there to get one.",
            ConnectionState.SignedOut => "Press S to sign in.",
            ConnectionState.Failed => selected.Problem,
            _ => "Asking the server …",
        };
    }

    private void SelectChosenModel(ServerConnection connection)
    {
        var chosen = Shell.Store.Current.ModelFrom(connection.Models);
        if (chosen == null) return;
        _models.SelectKey(chosen.Id);
        _addressOfShownModels = connection.Server.Address;
    }

    public override void OnKeyPressed(KeyEvent e)
    {
        switch (e.Key.Key)
        {
            case ConsoleKey.Escape: Shell.ReturnToChat(); break;
            case ConsoleKey.A: Shell.ShowAddServer(); break;
            case ConsoleKey.R: Check(); break;
            case ConsoleKey.LeftArrow: Shell.Focus(_servers); break;
            case ConsoleKey.RightArrow: Shell.Focus(_models); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void LayoutChildren(Rect area)
    {
        _panes.Layout(area with { Y = area.Y + 2, Height = area.Height - 4 });
        Shell.Notice.Layout(Shell.Notice.Visible ? new Rect(area.X + 1, area.Y + area.Height - 1, area.Width - 2, 1) : default);
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var x = surface.DrawText(1, 0, " ◆ droll ", "brand") + 1;
        surface.DrawText(x, 0, "Servers and agents", "title");
        if (!Shell.Notice.IsShown) surface.DrawText(1, surface.Height - 1, Cells.Clip(Keys, surface.Width - 2), "hint");
    }

    private string Keys
    {
        get
        {
            if (_servers.Selected == null) return "Enter add a server · Esc back";
            if (_models.Focused) return "Space agent or not · ← servers · Esc back";
            return "Enter chat · → models · Space default · S sign in · Del remove · Esc back";
        }
    }
}
