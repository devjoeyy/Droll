using Droll.Client.Configuration;
using Droll.Client.Connection;
using System.Net;
using System.Runtime.Versioning;
using System.Web;

namespace Droll.Tests.Client;

public class ConnectionTests(TestServer server) : IClassFixture<TestServer>
{
    private Uri Address => new($"https://localhost:{server.Port}/");

    private Action<Uri> Browser(string email, Func<string, string>? tamper = null) => uri => Task.Run(async () =>
    {
        Assert.Equal("https://github.com/login/oauth/authorize", uri.GetLeftPart(UriPartial.Path));
        var query = HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal(("client", "user:email", "S256"), (query["client_id"], query["scope"], query["code_challenge_method"]));
        var redirect = query["redirect_uri"]!;
        Assert.StartsWith("http://127.0.0.1:", redirect);
        server.GitHub.Codes["code"] = new(query["code_challenge"]!, redirect, (email, true));

        using var http = new HttpClient();
        using var idle = new System.Net.Sockets.TcpClient("127.0.0.1", new Uri(redirect).Port);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(redirect + "favicon.ico")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(redirect + "?code=code&state=guessed")).StatusCode);
        Page = await http.GetStringAsync($"{redirect}{tamper?.Invoke(query["state"]!) ?? $"?code=code&state={query["state"]}"}");
    });

    private volatile string Page = "";

    private static CancellationToken Soon => new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;

    [Fact]
    public async Task Signs_in_and_out()
    {
        var (config, fingerprint) = await ServerClient.DiscoverAsync(Address, Soon);
        Assert.Equal(server.Fingerprint, fingerprint);
        using var client = new ServerClient(Address, fingerprint);

        var refused = await Assert.ThrowsAsync<ServerException>(() => new GitHubLogin(client, config.GithubClientId, fingerprint).RunAsync(Browser("stranger@example.com"), Soon));
        Assert.Contains("not allowed", refused.Message);
        await Assert.ThrowsAsync<ServerException>(() => new GitHubLogin(client, config.GithubClientId, new string('0', 64)).RunAsync(Browser(TestServer.AllowedEmail), Soon));
        var cancelled = await Assert.ThrowsAsync<LoginException>(() => new GitHubLogin(client, config.GithubClientId, fingerprint).RunAsync(Browser(TestServer.AllowedEmail, state => $"?error=access_denied&state={state}"), Soon));
        Assert.Contains("cancelled", cancelled.Message);
        Assert.DoesNotContain(server.Sessions.Snapshot(), s => s.Device == Environment.MachineName);

        var session = await new GitHubLogin(client, config.GithubClientId, fingerprint).RunAsync(Browser(TestServer.AllowedEmail), Soon);
        Assert.Equal(TestServer.AllowedEmail, session.Email);
        for (var i = 0; i < 50 && !Page.Contains("signed in"); i++) await Task.Delay(50);
        Assert.Contains("You are signed in", Page);

        using var signedIn = new ServerClient(Address, fingerprint, session.AccessToken);
        await signedIn.GetModelsAsync(Soon);
        await signedIn.SignOutAsync(Soon);
        await Assert.ThrowsAsync<SessionEndedException>(() => signedIn.GetModelsAsync(Soon));
    }

    [Fact]
    public async Task Connections_know_which_servers_are_ready()
    {
        var store = new ClientStore(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N")));
        var token = ClientStore.Protect(server.Sessions.Create(TestServer.AllowedEmail, "test").Token);
        var ready = new SavedServer(Address.AbsoluteUri, server.Fingerprint, "ready") { Token = token };
        store.Update(s => s.WithServer(ready)
            .WithServer(new SavedServer("https://localhost:1/", "A", "off") { Token = token })
            .WithServer(new SavedServer("https://localhost:2/", "B", "new")));
        var connections = new ServerConnections(store);
        Assert.Equal([ConnectionState.Unknown, ConnectionState.Unknown, ConnectionState.SignedOut], connections.All.Select(c => c.State));
        await connections.CheckAllAsync();
        Assert.Equal([ConnectionState.Ready, ConnectionState.Failed, ConnectionState.SignedOut], connections.All.Select(c => c.State));
        Assert.Contains("Nothing answers at localhost:1", connections.All[1].Problem);

        store.Update(s => s.WithServer(ready with { Token = ClientStore.Protect("droll_wrong") }));
        await connections.CheckAllAsync();
        Assert.Equal(ConnectionState.SignedOut, connections.All[0].State);
        Assert.Empty(connections.Agents);
    }

    [ModelFact]
    public async Task Models_of_other_servers_are_agents()
    {
        var store = new ClientStore(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N")));
        var here = new SavedServer(Address.AbsoluteUri, server.Fingerprint, "HERE") { Token = ClientStore.Protect(server.Sessions.Create(TestServer.AllowedEmail, "test").Token) };
        store.Update(s => s.WithServer(new SavedServer("https://localhost:2/", "B", "chat")).WithServer(here));
        var connections = new ServerConnections(store);
        await connections.CheckAllAsync();
        var agent = connections.Agents.Single(a => a.Model.Id == server.ModelId);
        Assert.Equal($"{server.ModelId}@HERE", agent.Name);

        store.Update(s => s.WithServer(here with { AgentChoices = new() { [server.ModelId] = false } }));
        Assert.DoesNotContain(connections.Agents, a => a.Model.Id == server.ModelId);
    }

    [Fact]
    public async Task Another_certificate_gets_nothing()
    {
        using var client = new ServerClient(Address, new string('0', 64), "droll_secret");
        var e = await Assert.ThrowsAsync<CertificateChangedException>(() => client.GetModelsAsync(Soon));
        Assert.Equal(server.Fingerprint, e.Actual);
    }

    [Fact]
    public async Task Nobody_there()
    {
        using var client = new ServerClient(new Uri("https://localhost:1/"), server.Fingerprint);
        await Assert.ThrowsAsync<ServerUnreachableException>(() => client.GetModelsAsync(Soon));
    }

    [Fact]
    public async Task Cancelling_a_login_stops_waiting()
    {
        using var client = new ServerClient(Address, server.Fingerprint);
        using var cancel = new CancellationTokenSource(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new GitHubLogin(client, "client", server.Fingerprint).RunAsync(_ => { }, cancel.Token));
    }

    [ModelFact]
    public async Task Streams_an_answer()
    {
        using var client = new ServerClient(Address, server.Fingerprint, server.Sessions.Create(TestServer.AllowedEmail, "test").Token);
        var events = new List<StreamEvent>();
        await foreach (var e in client.ChatAsync(new CompletionRequest { Messages = [Droll.Client.Agents.Conversation.User("What is the capital of France? One word.")], ReasoningEffort = "none", MaxTokens = 50 }, default)) events.Add(e);
        Assert.Contains("Paris", string.Concat(events.OfType<AnswerPart>().Select(p => p.Delta.Content)));
        Assert.Equal("stop", events.OfType<AnswerEnd>().Single().Reason);
        Assert.True(events.OfType<AnswerUsage>().Single().Usage.TotalTokens > 0);
    }

    [Theory]
    [InlineData("localhost", "https://localhost:5443/")]
    [InlineData(" 192.168.1.20 ", "https://192.168.1.20:5443/")]
    [InlineData("desktop:6000", "https://desktop:6000/")]
    [InlineData("https://desktop:443/", "https://desktop/")]
    [InlineData("[::1]:7000", "https://[::1]:7000/")]
    [InlineData("http://desktop", null)]
    [InlineData("", null)]
    [InlineData("desktop:99999", null)]
    [InlineData("user@desktop", null)]
    [InlineData("desktop/path", null)]
    public void Addresses(string text, string? expected)
    {
        Assert.Equal(expected != null, ServerAddress.TryParse(text, out var address, out var error));
        if (expected != null) Assert.Equal(expected, address.AbsoluteUri);
        else Assert.NotEmpty(error);
    }

    [Fact]
    public void The_token_is_not_stored_readable()
    {
        var stored = ClientStore.Protect("droll_secret");
        Assert.Equal("droll_secret", ClientStore.Unprotect(stored));
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal("", ClientStore.Unprotect("bm90IGl0"));
        Assert.DoesNotContain("droll_secret", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(stored)));
    }

    [LinuxFact, UnsupportedOSPlatform("windows")]
    public void Only_this_user_can_read_the_settings()
    {
        var folder = Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N"));
        new ClientStore(folder).Update(s => s);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(folder));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(folder, "client.json")));
        Directory.Delete(folder, true);
    }
}
