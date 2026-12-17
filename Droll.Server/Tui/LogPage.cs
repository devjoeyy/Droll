namespace Droll.Server.Tui;

public class LogPage : Page
{
    private readonly Entries _entries;

    public LogPage(TuiContext context) : base(context, "Log")
    {
        _entries = new Entries(context.Log);
        Root = Box("Log", new FollowNewContentPanel("log", Theme.ScrollBar) { VisibleChildren = { _entries } });
    }

    public override TuiComponent Root { get; }
    public override string Hints => "↑↓ scroll · End newest · F everything / important";

    public override bool OnKey(ConsoleKeyInfo key)
    {
        if (key.Key != ConsoleKey.F) return false;
        _entries.ShowEverything = !_entries.ShowEverything;
        return true;
    }

    private class Entries(ServerLog log) : LineView("entries", Theme.Words)
    {
        private (long Version, bool Everything) _shown;

        public bool ShowEverything { get; set; }

        public override void Update(int deltaTicks)
        {
            if (_shown == (log.Version, ShowEverything)) return;
            _shown = (log.Version, ShowEverything);
            Invalidate();
        }

        protected override IEnumerable<TextLine> Render(int width) => log.Snapshot(ShowEverything ? LogLevel.Trace : LogLevel.Information).Select(entry => new TextLine(
        [
            TextSpan.Decor(" "),
            new TextSpan($"{entry.Time:HH:mm:ss}  ", "detail"),
            new TextSpan(entry.Source.PadRight(10), "info"),
            TextSpan.Clip(entry.Text.ReplaceLineEndings(" "), width - 21, entry.Level switch { LogLevel.Error => "error", LogLevel.Warning => "warning", LogLevel.Information => "", _ => "hint" }),
        ]));
    }
}
