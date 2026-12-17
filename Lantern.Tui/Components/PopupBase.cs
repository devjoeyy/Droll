using Lantern.Tui.Eventing;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public abstract class PopupBase : TuiComponent
{
    protected PopupBase(string style) : base(Guid.NewGuid().ToString(), style) { }

    public TuiComponent? Child { get; set; }
    public Action? OnClosed { get; set; }
    public abstract bool Modal { get; }

    internal VisualTree? Tree { get; set; }
    public bool IsOpen => Tree != null;
    public void Close() => Tree?.Close(this);

    public override List<TuiComponent> VisibleChildren => Child != null ? [Child] : [];

    protected internal abstract Rect AreaIn(Rect screen);
    protected internal virtual bool ClosesWithClickAt(int x, int y) => false;

    protected static int PercentOf(int length, int percent) => length * percent / 100;

    protected int ContentWidthIn(Rect screen)
    {
        var widest = PercentOf(screen.Width, PWidth);
        return Math.Min(MeasureWidth(widest), widest);
    }

    protected int ContentHeightIn(Rect screen, int width) => Math.Min(MeasureHeight(width), PercentOf(screen.Height, PHeight));

    public override void OnKeyPressed(KeyEvent keyEvent)
    {
        if (keyEvent.Key is not ({ Key: ConsoleKey.Escape } or { Key: ConsoleKey.C, Modifiers: ConsoleModifiers.Control })) return;
        Close();
        keyEvent.Handled = true;
    }
}
