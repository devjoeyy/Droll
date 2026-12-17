using Droll.Client.Configuration;
using Droll.Client.Connection;

namespace Droll.Client.Tui;

public class ConnectScreen : ServerScreen
{
    public ConnectScreen(ClientShell shell, string problem = "") : base(shell, submit => new StartStep(AddressOf(shell.Store.Current.Server), submit, shell.ShowServers, shell.Quit))
    {
        var server = shell.Store.Current.Server;
        if (server == null) AskAddress(problem);
        else if (server.IsSignedIn && problem.Length == 0) Open(server);
        else AskToSignIn(server, problem);
    }

    private static string AddressOf(SavedServer? server) => server != null ? new Uri(server.Address).Authority : "localhost";

    protected override void Open(SavedServer server) => Start($"Connecting to {server.Name}", server, async token =>
    {
        var client = ServerClient.For(server);
        try
        {
            var models = await client.GetModelsAsync(token);
            Post(token, () =>
            {
                Shell.Store.Update(s => s.WithChatServer(server));
                Shell.ShowChat(server, client, models);
            });
        }
        catch
        {
            client.Dispose();
            throw;
        }
    });
}
