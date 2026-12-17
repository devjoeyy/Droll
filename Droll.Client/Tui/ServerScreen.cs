using Droll.Client.Configuration;
using Droll.Client.Connection;
using Lantern.Tui;

namespace Droll.Client.Tui;

public abstract class ServerScreen : Screen
{
    private const int ContentWidth = 76;
    private const int BannerHeight = 8;
    private readonly Banner _banner = new(() => true);
    private readonly AddressStep _address;
    private ConnectStep _step;
    private CancellationTokenSource _cancel = new();

    protected ServerScreen(ClientShell shell, Func<Action<Uri>, AddressStep> createAddressStep) : base(shell, Theme.Words)
    {
        _address = createAddressStep(Submit);
        _step = _address;
    }

    public override List<TuiComponent> VisibleChildren => [_banner, _step, Shell.Notice];

    protected abstract void Open(SavedServer server);

    public override bool OnInterrupt()
    {
        if (!_step.IsWorking) return false;
        AskAddress();
        return true;
    }

    protected void AskAddress(string problem = "")
    {
        _cancel.Cancel();
        _address.Problem = problem;
        _step = _address;
    }

    protected void AskToSignIn(SavedServer server, string problem = "")
    {
        _cancel.Cancel();
        _step = new SignInStep(server, () => SignIn(server), () => AskAddress()) { Problem = problem };
    }

    private void Submit(Uri address)
    {
        var known = Shell.Store.Current.AllServers.FirstOrDefault(s => new Uri(s.Address) == address);
        if (known == null) Discover(address);
        else if (known.IsSignedIn) Open(known);
        else SignIn(known);
    }

    private void Discover(Uri address) => Start($"Looking for a Droll server at {address.Authority}", null, async token =>
    {
        var (config, fingerprint) = await ServerClient.DiscoverAsync(address, token);
        var server = new SavedServer(address.AbsoluteUri, fingerprint, Cells.Clean(config.ServerName ?? address.Host).ReplaceLineEndings(" "));
        Post(token, () => _step = new TrustStep(server, () => Trust(server), () => AskAddress()));
    });

    private void Trust(SavedServer server)
    {
        Shell.Store.Update(s => s.WithServer(server));
        SignIn(server);
    }

    private void SignIn(SavedServer server) => Start("Getting ready to sign in", server, async token =>
    {
        using var client = ServerClient.For(server.SignedOut());
        var config = await client.GetConfigAsync(token);
        var login = new GitHubLogin(client, config.GithubClientId ?? "", server.Fingerprint);
        var session = await login.RunAsync(address => Post(token, () => WaitForBrowser(server, address)), token);
        var signedIn = server with { Token = ClientStore.Protect(session.AccessToken), Email = session.Email };
        Post(token, () =>
        {
            Shell.Store.Update(s => s.WithServer(signedIn));
            Open(signedIn);
        });
    });

    private void WaitForBrowser(SavedServer server, Uri address)
    {
        void OpenBrowser() => Shell.OpenBrowser(address);
        void Copy()
        {
            Clipboard.SetText(address.AbsoluteUri);
            Shell.Notify("The address was copied.");
        }
        _step = new BrowserStep(address, OpenBrowser, Copy, () => AskToSignIn(server));
        OpenBrowser();
    }

    protected void Start(string what, SavedServer? server, Func<CancellationToken, Task> work)
    {
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        _step = new BusyStep(what, () => AskAddress());
        Task.Run(async () =>
        {
            try
            {
                await work(token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Post(token, () => ShowProblem(e, server));
            }
        }, CancellationToken.None);
    }

    private void ShowProblem(Exception problem, SavedServer? server)
    {
        if (server == null || problem is ServerUnreachableException) AskAddress(problem.Message);
        else if (problem is CertificateChangedException changed)
        {
            var replaced = server.SignedOut() with { Fingerprint = changed.Actual };
            _step = new ChangedStep(replaced, changed.Expected, () => Discover(new Uri(server.Address)), () => AskAddress());
        }
        else AskToSignIn(server, problem.Message);
    }

    protected void Post(CancellationToken token, Action action) => Shell.Post(() =>
    {
        if (!token.IsCancellationRequested) action();
    });

    protected override void LayoutChildren(Rect area)
    {
        var width = Math.Min(ContentWidth, area.Width - 4);
        var x = area.X + (area.Width - width) / 2;
        var rows = _step.MeasureHeight(width);
        var fitsBanner = area.Height >= BannerHeight + rows + 2;
        var roomy = area.Height >= 30;
        var above = roomy ? Math.Max(1, (area.Height - 26) / 2) : 0;
        var bannerRows = fitsBanner ? above + BannerHeight + (roomy ? 1 : 0) : 0;
        _banner.Layout(area with { Height = bannerRows });
        _step.Layout(new Rect(x, area.Y + (fitsBanner ? above + BannerHeight : 0) + 1, width, rows));
        Shell.Notice.Layout(new Rect(area.X + 1, area.Y + area.Height - 1, area.Width - 2, 1));
    }
}
