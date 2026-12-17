using Lantern.Tui.Eventing;
using Lantern.Tui.Input;
using Lantern.Tui.Platform;
using Lantern.Tui.Rendering;
using Lantern.Tui.Working;
using System.Diagnostics;

namespace Lantern.Tui;

public class TuiApp
{
    private const int FrameMilliseconds = 16;

    private readonly PostedActions _posted = new();
    private volatile bool _running;
    private IScreen? _screen;
    private ConsoleInput? _input;
    private ResizeEvent? _screenSize;
    private bool _useMouse = true;

    public VisualTree VisualTree { get; } = new();
    public WorkQueue Workers { get; } = new();
    public EventLoop EventLoop { get; } = new();
    public bool Running => _running;

    public bool UseMouse
    {
        get => _useMouse;
        set
        {
            _useMouse = value;
            if (_input == null) return;
            MouseActive = _input.UseMouse(value);
            if (!MouseActive) VisualTree.ForgetPointer();
        }
    }
    public bool MouseActive { get; private set; }

    public Action<string>? OnCopied { get => VisualTree.OnCopied; set => VisualTree.OnCopied = value; }

    public Action<EventBase>? OnEvent { get; set; }

    public void UseAnsiRendering() => _screen = new AnsiScreen();

    public void Post(Action action) => _posted.Add(action);

    public void Quit() => _running = false;

    public async Task Run(string title)
    {
        if (_running) return;
        if (VisualTree.Root == null) throw new InvalidOperationException("Set VisualTree.Root before running the app.");
        if (Console.IsInputRedirected) throw new InvalidOperationException("The app needs an interactive terminal.");
        if (_screen == null) UseAnsiRendering();

        _running = true;
        try
        {
            await ShowUntilQuit(title, _screen!);
        }
        finally
        {
            _running = false;
            Workers.CancelAll();
        }
    }

    private async Task ShowUntilQuit(string title, IScreen screen)
    {
        using var controlC = new ControlCAsKey(Quit);
        try
        {
            screen.BeginSession(title);
            BeginEvents();
            VisualTree.FocusFirst();
            await ShowFrames(screen);
        }
        finally
        {
            await EndEvents();
            screen.EndSession();
        }
    }

    private void BeginEvents()
    {
        _input = ConsoleInput.Create();
        EventLoop.AddAndBegin(_posted); // first, the keys after it can depend on it
        EventLoop.AddAndBegin(_input);
        EventLoop.AddAndBegin(new WindowSize());
        MouseActive = _input.UseMouse(_useMouse);
        EventLoop.Start();
    }

    private async Task EndEvents()
    {
        await EventLoop.Stop();
        _input = null;
        _screenSize = null;
        MouseActive = false;
        VisualTree.ForgetPointer();
    }

    private async Task ShowFrames(IScreen screen)
    {
        var previous = Stopwatch.GetTimestamp();
        while (true)
        {
            HandleWaitingEvents();
            if (!_running) return;
            Workers.Update();

            var now = Stopwatch.GetTimestamp();
            var deltaTicks = (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(previous, now).Ticks);
            previous = now;
            ShowFrame(screen, deltaTicks);
            await EventLoop.WaitAsync(FrameMilliseconds);
        }
    }

    private void ShowFrame(IScreen screen, int deltaTicks)
    {
        VisualTree.Update(deltaTicks);
        if (_screenSize == null) return;
        VisualTree.Layout(_screenSize.Width, _screenSize.Height);
        VisualTree.Draw(deltaTicks, screen.BeginFrame(_screenSize.Width, _screenSize.Height));
        screen.EndFrame();
    }

    private void HandleWaitingEvents()
    {
        foreach (var next in EventLoop.TakeWaiting())
        {
            if (!_running) return;
            Handle(next);
        }
    }

    internal void Handle(EventBase next)
    {
        if (next is PostedAction posted)
        {
            posted.Run();
            return;
        }
        if (next is ResizeEvent size) _screenSize = size;
        VisualTree.Handle(next);
        if (!next.Handled) OnEvent?.Invoke(next);
        if (!next.Handled && IsControlC(next)) Quit();
    }

    private static bool IsControlC(EventBase e) => e is KeyEvent { Key: { Key: ConsoleKey.C, Modifiers: ConsoleModifiers.Control } };
}
