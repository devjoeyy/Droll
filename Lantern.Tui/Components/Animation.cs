using Lantern.Tui.Animations;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class Animation : TuiComponent
{
    private static readonly TimeSpan LongestStep = TimeSpan.FromMilliseconds(500);
    private TimeSpan _time;
    private TimeSpan _sinceLastStep;

    public Animation() { }
    public Animation(string id, string style = "") : base(id, style) { }

    public List<AnimationLayer> Layers { get; init; } = [];
    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(100);
    public int Rows { get; set; } = 1;

    public override int MeasureHeight(int width) => Rows;

    public override void Update(int deltaTicks)
    {
        _sinceLastStep += TimeSpan.FromTicks(deltaTicks);
        if (_sinceLastStep < Interval) return;
        var step = _sinceLastStep < LongestStep ? _sinceLastStep : LongestStep;
        _sinceLastStep = TimeSpan.Zero;
        _time += step;
        var area = new Size(ActualRect.Width, ActualRect.Height);
        foreach (var layer in Layers) layer.Advance(step.TotalSeconds, area);
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        foreach (var layer in Layers) layer.Draw(surface, _time.TotalSeconds);
    }
}
