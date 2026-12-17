using Droll.Server.Inference;
using Droll.Server.Security;
using System.Diagnostics;

namespace Droll.Server.Tui;

public class HomePage : Page
{
    private const int ValueColumn = 12;
    private const int MaxEntries = 100;
    private static readonly TimeSpan SampleTime = TimeSpan.FromMilliseconds(500);
    private readonly Queue<double> _speeds = new();
    private long _lastTokens;
    private long _lastSample = Stopwatch.GetTimestamp();
    private readonly Button _networkAddressButton;
    private string _networkAddress = "";

    public HomePage(TuiContext context) : base(context, "Home")
    {
        _networkAddressButton = new Button("", $"fg-{Theme.Cool} bg-{Theme.Selected} hover:fg-{Theme.Text}") { AutoWidth = true, AutoHeight = true, MouseOnly = true, Command = ToggleNetworkAddress };
        ShowLocalAddress();
        var address = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            AutoHeight = true,
            VisibleChildren = { new Facts(ValueColumn - 1, AddressFact) { Indent = 1, AutoWidth = true, AutoHeight = true }, _networkAddressButton },
        };
        var server = new StackPanel
        {
            VisibleChildren =
            {
                new Facts(ValueColumn - 1, StatusFact) { Indent = 1, AutoHeight = true },
                address,
                new Facts(ValueColumn - 1, ServerFacts) { Indent = 1, AutoHeight = true },
            },
        };
        var status = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            AutoHeight = true,
            VisibleChildren =
            {
                Box("Server", server),
                Box("Engine", new Canvas(DrawEngine, $"{Theme.Words} {Theme.Gauges}") { Rows = 6 }),
            },
        };
        var speed = Box("Tokens per second", new Canvas(DrawSpeed, $"{Theme.Words} slow:fg-#ff6a3d fast:fg-#ffe29a") { Rows = 3 });
        speed.AutoHeight = true;
        Root = new StackPanel
        {
            VisibleChildren = { new Banner(() => context.Settings.Current.Snow) { AutoHeight = true }, status, speed, Box("Activity", new TextView(Activity, Theme.Words) { Indent = 1 }) },
        };
    }

    public override TuiComponent Root { get; }

    private void Sample()
    {
        var elapsed = Stopwatch.GetElapsedTime(_lastSample);
        if (elapsed < SampleTime) return;
        var tokens = Context.Models.TokensWritten;
        _speeds.Enqueue((tokens - _lastTokens) / elapsed.TotalSeconds);
        while (_speeds.Count > 400) _speeds.Dequeue();
        _lastTokens = tokens;
        _lastSample = Stopwatch.GetTimestamp();
    }

    public override string Hints => "I address in the network";

    public override bool OnKey(ConsoleKeyInfo key)
    {
        if (key.Key != ConsoleKey.I) return false;
        ToggleNetworkAddress();
        return true;
    }

    private void ToggleNetworkAddress()
    {
        if (_networkAddress.Length > 0) ShowLocalAddress();
        else ShowNetworkAddress();
    }

    private void ShowLocalAddress()
    {
        _networkAddress = "";
        _networkAddressButton.Text = " show IP ";
    }

    private void ShowNetworkAddress()
    {
        var address = NetworkAddresses.Local().FirstOrDefault();
        if (address == null)
        {
            Context.NotifyError("This computer is not connected to a network.");
            return;
        }
        _networkAddress = address.ToString();
        _networkAddressButton.Text = " hide IP ";
        if (!Context.Settings.Current.AllowRemoteConnections) Context.Notify("Other computers cannot connect yet. Press 5 and change \"Reachable from\".");
    }

    private IEnumerable<Fact> AddressFact()
    {
        var host = _networkAddress.Length > 0 ? _networkAddress : "localhost";
        yield return new("Address", $"{host}:{Context.Settings.Current.Port} ", "info");
    }

    private IEnumerable<Fact> StatusFact()
    {
        var api = Context.Api;
        yield return api.Running ? new("Status", "● listening", "ok") : new("Status", api.Error.Length > 0 ? $"● {api.Error}" : "● starting", "error");
    }

    private IEnumerable<Fact> ServerFacts()
    {
        var settings = Context.Settings.Current;
        yield return new("Reachable", settings.AllowRemoteConnections ? "from the whole network" : "from this computer only");
        yield return settings.GitHubConfigured ? new("Sign in", $"GitHub, {settings.AllowedEmails.Length} allowed", "ok") : new("Sign in", "GitHub is not set up yet", "warning");
        yield return new("Devices", $"{Context.Sessions.Snapshot().Count} signed in");
        yield return new("Identity", Context.Certificate.DisplayFingerprint, "hint");
    }

    private void DrawEngine(IDrawSurface surface)
    {
        void Line(int y, string label, string value, string specifier = "")
        {
            surface.DrawText(1, y, label, "label");
            surface.DrawText(ValueColumn, y, Cells.Clip(value, surface.Width - ValueColumn - 1), specifier);
        }

        var models = Context.Models;
        var gpu = Context.Gpu;
        if (gpu != null)
        {
            Line(0, "GPU", gpu.Name);
            surface.DrawText(1, 1, "Memory", "label");
            var text = $" {Format.Bytes(gpu.UsedBytes)} / {Format.Bytes(gpu.TotalBytes)} ";
            var share = (double)gpu.UsedBytes / Math.Max(1, gpu.TotalBytes);
            surface.DrawGauge(ValueColumn, 1, surface.Width - ValueColumn - text.Length, share, share > 0.92 ? "gauge-full gauge" : "gauge");
            surface.DrawTextRight(1, text);
        }
        else Line(0, "GPU", "not in use, models run on the CPU");

        var row = 2;
        var loading = models.LoadingModel;
        var hasRoomForContext = models.Loaded.Count == 1 && loading == null;
        foreach (var model in models.Loaded.Take(2))
        {
            Line(row++, "Model", model.Info.Id, "ok");
            Line(row++, "Runs on", model.Plan.ToString(), "hint");
            if (hasRoomForContext) Line(row++, "Context", $"{Format.Count(model.TokensInMemory)} / {Format.Count(model.ContextSize)} tokens in memory", "hint");
        }
        if (loading != null && row < surface.Height)
        {
            Line(row++, "Loading", loading, "warning");
            surface.DrawGauge(ValueColumn, row, surface.Width - ValueColumn - 1, models.LoadingProgress);
        }
        else if (row == 2) Line(2, "Model", "none loaded, the first request loads one", "hint");
    }

    private void DrawSpeed(IDrawSurface surface)
    {
        Sample();
        var (slow, fast) = (surface.ColorOf("slow"), surface.ColorOf("fast"));
        const string Levels = " ▁▂▃▄▅▆▇█";
        var visible = _speeds.TakeLast(surface.Width - 2).ToArray();
        var highest = Math.Max(20, visible.DefaultIfEmpty(0).Max());
        var steps = surface.Height * 8;
        for (var i = 0; i < visible.Length; i++)
        {
            var filled = (int)Math.Round(visible[i] / highest * steps);
            if (visible[i] > 0) filled = Math.Max(1, filled);
            for (var row = 0; row < surface.Height; row++)
            {
                var level = Math.Clamp(filled - (surface.Height - 1 - row) * 8, 0, 8);
                if (level > 0) surface.DrawText(surface.Width - 1 - visible.Length + i, row, Levels[level].ToString(), Color.Mix(slow, fast, visible[i] / highest));
            }
        }
        if (highest > 20) surface.DrawText(1, 0, $"{highest:0} at most", "hint");
        else if (visible.All(s => s == 0)) surface.DrawText(1, 0, "quiet", "hint");
    }

    private IEnumerable<TextLine> Activity(int width)
    {
        var steps = OpenSteps().ToList();
        foreach (var step in steps) yield return new TextLine(step, "warning");
        if (steps.Count > 0) yield return TextLine.Empty;

        foreach (var job in Context.Models.Jobs)
        {
            var state = job.State switch
            {
                JobState.Waiting => "waits for its turn",
                JobState.Loading => $"loads the model {job.Progress:P0}",
                JobState.Reading => $"reads {job.Progress:P0}",
                _ => $"writes, {job.Tokens} tokens at {job.TokensPerSecond:0}/s"
            };
            yield return new TextLine([TextSpan.Decor("▸ ", "mark"), new TextSpan(job.Owner + " "), new TextSpan($"{state} · {job.Model} · {Format.Duration(job.Clock.Elapsed)}", "hint")]);
        }

        foreach (var entry in Context.Log.Snapshot(LogLevel.Information).AsEnumerable().Reverse().Take(MaxEntries))
        {
            var specifier = entry.Level switch { LogLevel.Error => "error", LogLevel.Warning => "warning", _ => "hint" };
            yield return new TextLine([new TextSpan($"{entry.Time:HH:mm:ss}  ", "detail"), TextSpan.Clip(entry.Text.ReplaceLineEndings(" "), width - 10, specifier)]);
        }
    }

    private IEnumerable<string> OpenSteps()
    {
        if (Context.Library.Models.Count == 0) yield return "Next: get a model, press 3";
        if (!Context.Settings.Current.GitHubConfigured) yield return "Next: set up GitHub sign in, press 5";
    }
}
