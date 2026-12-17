using Droll.Client.Configuration;

namespace Droll.Client.Tui;

public class AddServerScreen : ServerScreen
{
    public AddServerScreen(ClientShell shell) : base(shell, submit => new AddressStep("", submit, shell.ShowServers)) { }

    public AddServerScreen(ClientShell shell, SavedServer server) : this(shell) => AskToSignIn(server);

    protected override void Open(SavedServer server) => Shell.ShowServers();
}
