using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using System.Diagnostics;

namespace Lantern.Tui.Components;

public class Notice(string id, string style) : TuiComponent(id, style)
{
    private record Content(string Text, bool Error, long Time);
    private volatile Content? _content;

    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(4);
    public bool Visible
    {
        get
        {
            var content = _content;
            return content != null && Stopwatch.GetElapsedTime(content.Time) < Duration;
        }
    }
    public override string StateSpecifier => _content is { Error: true } ? "error" : base.StateSpecifier;

    public void Show(string text, bool error = false) => _content = new(text, error, Stopwatch.GetTimestamp());

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        if (Visible) surface.DrawText(0, 0, Cells.Clip(_content!.Text, surface.Width));
    }
}
