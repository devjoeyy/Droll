using Droll.Server.Inference;
using System.Diagnostics;

namespace Droll.Server.Tui;

public class Shell : TuiComponent
{
    public const int MinimumWidth = 90;
    public const int MinimumHeight = 30;
    private const string Name = " ◆ droll ";
    private readonly TuiContext _context;
    private readonly Page[] _pages;
    private readonly TabBar _tabs;
    private int _current;
    private long _gpuTime;
    private Task _gpuQuery = Task.CompletedTask;

    public Shell(TuiContext context) : base("shell", $"{Theme.Words} {Theme.Brand}")
    {
        _context = context;
        context.App.OnCopied = _ => context.Notify("Copied.");
        _pages = [new HomePage(context), new ModelsPage(context), new GetModelsPage(context), new DevicesPage(context), new SettingsPage(context), new LogPage(context)];
        _tabs = new TabBar("tabs", Theme.Tabs, [.. _pages.Select(p => p.Title)]) { ShowNumbers = true, OnSelected = Show };
    }

    private Page Page => _pages[_current];
    public override List<TuiComponent> VisibleChildren => [_tabs, Page.Root, _context.Notice];

    public override void Update(int deltaTicks)
    {
        if (!_gpuQuery.IsCompleted || (_gpuTime != 0 && Stopwatch.GetElapsedTime(_gpuTime).TotalSeconds < 1)) return;
        _gpuTime = Stopwatch.GetTimestamp();
        _gpuQuery = Task.Run(() => _context.Gpu = NativeRuntime.Gpu());
    }

    public override void OnKeyPressed(KeyEvent keyEvent)
    {
        var key = keyEvent.Key;
        if (key.Key == ConsoleKey.Q && key.Modifiers.HasFlag(ConsoleModifiers.Control)) _context.App.Quit();
        else if (IsControlC(key)) AskToQuit();
        else if (!_tabs.TrySelect(key) && !Page.OnKey(key)) return;
        keyEvent.Handled = true;
    }

    private static bool IsControlC(ConsoleKeyInfo key) => key is { Key: ConsoleKey.C, Modifiers: ConsoleModifiers.Control };

    private void AskToQuit()
    {
        var dialog = _context.Ask("Quit Droll", "Clients cannot reach this server anymore until you start it again. Ctrl+C again quits too.", "Quit", _context.App.Quit);
        dialog.OnKey = key =>
        {
            if (!IsControlC(key)) return false;
            _context.App.Quit();
            return true;
        };
    }

    private void Show(int index)
    {
        if (index == _current) return;
        _current = _tabs.Selected = index;
        Page.OnShown();
    }

    protected override void LayoutChildren(Rect area)
    {
        var tabsStart = Name.Length + 2;
        _tabs.Layout(new Rect(area.X + tabsStart, area.Y, area.Width - tabsStart, 1));
        Page.Root.Layout(area with { Y = area.Y + 1, Height = area.Height - 2 });
        if (_context.Notice.Visible) _context.Notice.Layout(new Rect(area.X + 1, area.Y + area.Height - 1, area.Width - 2, 1));
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        surface.DrawText(1, 0, Name, "brand");
        var jobs = _context.Models.Jobs.Count;
        if (jobs > 0) surface.DrawTextRight(0, $"● {jobs} running ", "ok");

        if (_context.Notice.IsShown) return;
        var bottom = surface.Height - 1;
        const string Global = "1-6 or F1-F6 pages · Ctrl+Q quit ";
        surface.DrawText(1, bottom, Cells.Clip(Page.Hints, surface.Width - Global.Length - 3), "hint");
        surface.DrawTextRight(bottom, Global, "detail");
    }
}
