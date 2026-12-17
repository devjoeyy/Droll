using Droll.Server;
using Droll.Server.Api;
using Droll.Server.Configuration;
using Droll.Server.Inference;
using Droll.Server.Models;
using Droll.Server.Security;
using Droll.Server.Tui;
using Lantern.Tui;
using System.Runtime.InteropServices;

var headless = args.Contains("--headless") || Console.IsInputRedirected || Console.IsOutputRedirected;

SettingsStore settings;
try
{
    settings = new SettingsStore(SettingsStore.DefaultDataDirectory);
}
catch (InvalidOperationException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

var log = new ServerLog(settings.DataDirectory) { Echo = headless };
AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("crash", "Unexpected error", e.ExceptionObject as Exception);
NativeRuntime.Initialize(settings.Current.UseGpu, log);

using var certificate = new ServerCertificate(settings.DataDirectory);
using var hubHttp = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
using var gitHubHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
var library = new ModelLibrary(settings, log);
var hub = new HuggingFaceClient(hubHttp, settings);
var downloads = new DownloadManager(hub, settings, library, log);
var sessions = new SessionStore(settings);
var models = new ModelManager(library, settings, log);
var signIn = new GitHubSignIn(new GitHubClient(gitHubHttp, settings, log), settings, sessions, certificate, log);
var api = new ApiHost(settings, library, models, sessions, signIn, certificate, log);

library.Refresh();
_ = models.RunIdleUnloadAsync();
await api.RestartAsync();

if (headless)
{
    if (!api.Running) return 1;
    if (!settings.Current.GitHubConfigured) log.Warn("auth", "GitHub sign in is not set up, so nobody can connect. Start Droll without --headless to set it up.");
    var stopped = new TaskCompletionSource();
    void Stop(PosixSignalContext signal)
    {
        signal.Cancel = true;
        stopped.TrySetResult();
    }
    using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
    using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
    await stopped.Task;
}
else
{
    var app = new TuiApp();
    var shell = new Shell(new TuiContext(app, settings, library, models, hub, downloads, sessions, api, certificate, log));
    app.VisualTree.Root = new MinimumSizePanel("root", Theme.Root, Shell.MinimumWidth, Shell.MinimumHeight, shell);
    await app.Run("Droll");
}

downloads.CancelAll();
await models.DisposeAsync(); // first, so that clients hear why their answer stops
await api.StopAsync();
return 0;
