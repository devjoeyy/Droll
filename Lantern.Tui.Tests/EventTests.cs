using Lantern.Tui.Input;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Lantern.Tui.Tests;

public class EventTests
{
    private class Source(int limit = 100) : IEventSource
    {
        public ConcurrentQueue<EventBase> Events { get; } = new();
        public Exception? Problem { get; set; }
        public int Thread { get; private set; }
        public string Calls { get; private set; } = "";
        public int Limit => limit;

        public Source Type(string text)
        {
            foreach (var character in text) Events.Enqueue(Key(character));
            return this;
        }

        public void Begin() => Calls += "begin ";
        public void End() => Calls += "end";

        public bool TryRead([NotNullWhen(true)] out EventBase? next)
        {
            Thread = Environment.CurrentManagedThreadId;
            return Problem != null ? throw Problem : Events.TryDequeue(out next);
        }
    }

    private class Batches(params EventBase[][] batches) : ConsoleInput
    {
        private readonly Queue<EventBase[]> _batches = new(batches);
        public override void Begin() { }
        public override void End() { }
        public override bool UseMouse(bool on) => on;
        protected override IEnumerable<EventBase> ReadBatch() => _batches.TryDequeue(out var batch) ? batch : [];
    }

    private static KeyEvent Key(char character, ConsoleKey key = ConsoleKey.A) => new(new ConsoleKeyInfo(character, key, false, false, false));
    private static MouseEvent Mouse(MouseAction action, int x) => new() { Action = action, Button = action == MouseAction.Move ? MouseButton.None : MouseButton.Left, ScreenX = x };

    private static EventLoop LoopOf(params IEventSource[] sources)
    {
        var loop = new EventLoop();
        foreach (var source in sources) loop.AddAndBegin(source);
        return loop;
    }

    private static string Take(EventLoop loop) => string.Join(' ', loop.TakeWaiting().Select(next => next switch
    {
        KeyEvent key => key.Key.KeyChar.ToString(),
        MouseEvent mouse => $"{mouse.Action}{mouse.ScreenX}",
        ResizeEvent size => $"{size.Width}x{size.Height}",
        _ => "?",
    }));

    [Fact]
    public void Only_the_latest_size_is_kept()
    {
        var (window, keys) = (new Source(), new Source());
        var loop = LoopOf(window, keys);
        foreach (var width in new[] { 80, 90, 100 })
        {
            window.Events.Enqueue(new ResizeEvent(width, 30));
            keys.Type("k");
            loop.Collect();
        }
        Assert.Equal("100x30 k k k", Take(loop));

        window.Events.Enqueue(new ResizeEvent(110, 30));
        loop.Collect();
        Assert.Equal("110x30", Take(loop));
    }

    [Fact]
    public void Only_the_latest_position_of_the_pointer_is_kept()
    {
        var mouse = new Source();
        var loop = LoopOf(mouse);
        foreach (var (action, x) in new[] { (MouseAction.Move, 1), (MouseAction.Move, 2), (MouseAction.Press, 2), (MouseAction.Drag, 3), (MouseAction.Drag, 4), (MouseAction.Release, 4), (MouseAction.Move, 5), (MouseAction.Wheel, 5), (MouseAction.Wheel, 5) })
            mouse.Events.Enqueue(Mouse(action, x));
        loop.Collect();
        Assert.Equal("Move2 Press2 Drag4 Release4 Move5 Wheel5 Wheel5", Take(loop));
    }

    [Fact]
    public void A_source_waits_until_the_app_catches_up()
    {
        var (keys, other) = (new Source(3).Type("abcdefgh"), new Source().Type("xyz"));
        var loop = LoopOf(keys, other);
        loop.Collect();
        loop.Collect();
        Assert.Equal(5, keys.Events.Count);
        Assert.Equal("a b c x y z", Take(loop));

        loop.Collect();
        Assert.Equal("d e f", Take(loop));
        loop.Collect();
        Assert.Equal("g h", Take(loop));
    }

    [Fact]
    public void A_source_that_never_stops_does_not_hold_up_the_others()
    {
        var window = new EndlessSizes();
        var loop = LoopOf(window, new Source().Type("k"));
        loop.Collect();
        Assert.Equal($"{((IEventSource)window).Limit}x1 k", Take(loop));
    }

    private class EndlessSizes : IEventSource
    {
        private int _width;
        public bool TryRead([NotNullWhen(true)] out EventBase? next)
        {
            next = new ResizeEvent(++_width, 1);
            return true;
        }
    }

    [Fact]
    public void Many_posted_actions_do_not_hold_up_keys()
    {
        var (posted, ran) = (new PostedActions(), new List<int>());
        for (var i = 0; i < 5000; i++)
        {
            var number = i;
            posted.Add(() => ran.Add(number));
        }
        var loop = LoopOf(posted, new Source().Type("k"));
        var ranBeforeKey = -1;
        while (ran.Count < 5000)
        {
            loop.Collect();
            foreach (var next in loop.TakeWaiting())
            {
                if (next is PostedAction action) action.Run();
                else ranBeforeKey = ran.Count;
            }
        }
        Assert.Equal(posted.Limit, ranBeforeKey);
        Assert.Equal(Enumerable.Range(0, 5000), ran);
    }

    [Fact]
    public async Task The_event_loop_collects_while_the_app_is_busy()
    {
        var keys = new Source().Type("a");
        var loop = LoopOf(keys);
        loop.Start();
        await loop.WaitAsync(5000);
        Assert.NotEqual(Environment.CurrentManagedThreadId, keys.Thread);
        keys.Type("b");
        await Task.Delay(100);
        Assert.Equal("a b", Take(loop));
        await loop.Stop();
    }

    [Fact]
    public async Task Sources_begin_when_they_are_added_and_end_with_the_loop()
    {
        var (first, second) = (new Source(), new Source().Type("b"));
        var loop = LoopOf(first);
        Assert.Equal("begin ", first.Calls);
        loop.Start();
        loop.AddAndBegin(second);
        await loop.WaitAsync(5000);
        Assert.Equal("b", Take(loop));
        await loop.Stop();
        Assert.Equal(("begin end", "begin end"), (first.Calls, second.Calls));

        second.Type("c");
        var third = new Source().Type("d");
        loop.AddAndBegin(third);
        loop.Start();
        await loop.WaitAsync(5000);
        Assert.Equal("d", Take(loop));
        await loop.Stop();
        Assert.Single(second.Events);
    }

    [Fact]
    public async Task A_source_that_fails_is_not_silent()
    {
        var broken = new Source { Problem = new InvalidOperationException("no keyboard") };
        var loop = LoopOf(broken);
        loop.Start();
        SpinWait.SpinUntil(() => broken.Thread != 0, 5000);
        await loop.Stop();
        Assert.Equal("no keyboard", Assert.Throws<InvalidOperationException>(loop.TakeWaiting).Message);
        Assert.Equal("begin end", broken.Calls);
    }

    [Fact]
    public async Task Waiting_for_events_ends()
    {
        var loop = LoopOf(new Source().Type("ab"));
        var started = Stopwatch.GetTimestamp();
        await loop.WaitAsync(20);
        Assert.True(Stopwatch.GetElapsedTime(started).TotalMilliseconds > 5);
        loop.Collect();
        Assert.True(loop.WaitAsync(5000).IsCompleted);
    }

    [Fact]
    public void Keys_that_come_together_are_pasted()
    {
        string Pasted(params EventBase[][] batches)
        {
            var (input, pasted) = (new Batches(batches), "");
            while (input.TryRead(out var next)) if (next is KeyEvent key) pasted += key.Pasted ? "p" : "-";
            return pasted;
        }
        Assert.Equal("-", Pasted([Key('a')]));
        Assert.Equal("pp", Pasted([Key('a'), Key('b')]));
        Assert.Equal("-p", Pasted([Key('a')], [Key('\r', ConsoleKey.Enter)]));
        Assert.Equal("--", Pasted([Key('\t', ConsoleKey.Tab)], [Key('a')]));
        Assert.Equal("-", Pasted([Key('a'), Mouse(MouseAction.Move, 1)]));
    }

    [Fact]
    public void The_app_gets_events_that_nothing_handled()
    {
        var app = new TuiApp();
        app.VisualTree.Root = new Button("", "") { Text = "go" };
        app.VisualTree.FocusFirst();
        var seen = new List<EventBase>();
        app.OnEvent = seen.Add;
        var (handled, unhandled) = (Key('\r', ConsoleKey.Enter), Key('x', ConsoleKey.X));
        foreach (var next in new EventBase[] { handled, unhandled, new PostedAction(() => { }) }) app.Handle(next);
        Assert.Equal([unhandled], seen);
    }
}
