using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class Spinner : TextComponent
{
    private long _sinceLastFrame;
    private int _frame;

    public Spinner() { }
    public Spinner(string id, string style = "") : base(id, style) { }

    public string[]? Frames { get; set; }
    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(100);
    public bool Spinning { get; set; } = true;

    private string[] ActiveFrames => Frames ?? Style.Get(StateSpecifier, "spinner", SpinnerStyle.Line) switch
    {
        SpinnerStyle.Dots => SpinnerFrames.Dots,
        SpinnerStyle.Circle => SpinnerFrames.Circle,
        SpinnerStyle.Blocks => SpinnerFrames.Blocks,
        SpinnerStyle.Pulse => SpinnerFrames.Pulse,
        SpinnerStyle.Bounce => SpinnerFrames.Bounce,
        _ => SpinnerFrames.Line
    };

    protected override string ShownText
    {
        get
        {
            var frames = ActiveFrames;
            return frames.Length > 0 ? $"{frames[_frame % frames.Length]} {Text}" : Text;
        }
    }

    public override void Update(int deltaTicks)
    {
        if (!Spinning) return;
        _sinceLastFrame += deltaTicks;
        if (_sinceLastFrame < Interval.Ticks) return;
        _sinceLastFrame = 0;
        _frame = (_frame + 1) % Math.Max(1, ActiveFrames.Length);
    }

    public static class SpinnerFrames
    {
        public static readonly string[] Line = ["|", "/", "-", "\\"];
        public static readonly string[] Dots = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];
        public static readonly string[] Circle = ["◐", "◓", "◑", "◒"];
        public static readonly string[] Blocks = ["▁", "▂", "▃", "▄", "▅", "▆", "▇", "█", "▇", "▆", "▅", "▄", "▃", "▂"];
        public static readonly string[] Pulse = ["░", "▒", "▓", "█", "▓", "▒"];
        public static readonly string[] Bounce = ["[=   ]", "[ =  ]", "[  = ]", "[   =]", "[  = ]", "[ =  ]"];
    }
}
