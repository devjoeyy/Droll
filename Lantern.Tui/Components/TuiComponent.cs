using Lantern.Tui.Eventing;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public abstract class TuiComponent
{
    private static readonly Rect NotShown = default;

    protected TuiComponent() : this(Guid.NewGuid().ToString(), "") { }
    protected TuiComponent(string id, string style)
    {
        Id = id;
        Style = DrawStyle.Parse(style);
    }

    public string Id { get; set; }
    public int PWidth { get; set; } = 100;
    public int PHeight { get; set; } = 100;
    public bool AutoWidth { get; set; }
    public bool AutoHeight { get; set; }
    public bool Focused { get; internal set; }
    public bool Disabled { get; set; }
    public bool Enabled => !Disabled && (Parent == null || Parent.Enabled);
    public virtual bool CanFocus => false;
    public bool MouseOnly { get; set; }

    public TuiComponent? Parent { get; private set; }
    public Rect ActualRect { get; private set; } = NotShown;
    public Rect VisibleRect => Parent == null ? ActualRect : ActualRect.Intersect(Parent.VisibleRect);
    public bool IsShown => !VisibleRect.IsEmpty;

    public Point? Pointer { get; internal set; }
    public bool Hovered => Pointer != null;
    public virtual string StateSpecifier => States(Focused, Hovered);
    protected string States(bool focused, bool hovered) => !Enabled ? "disabled" : (focused, hovered) switch
    {
        (true, true) => "focus hover",
        (true, false) => "focus",
        (false, true) => "hover",
        _ => ""
    };
    public DrawStyle Style { get; set; } = new();
    public bool ChildFocused
    {
        get
        {
            var hasFocus = false;
            Visit(c => hasFocus |= c.Focused);
            return hasFocus;
        }
    }
    public virtual List<TuiComponent> VisibleChildren => [];

    public virtual void Visit(Action<TuiComponent> action)
    {
        action(this);
        VisibleChildren.ForEach(c => c.Visit(action));
    }

    public void Layout(Rect area)
    {
        ActualRect = area.Shrink(Style.Get(StateSpecifier, "pd", new Padding(0)));
        foreach (var child in VisibleChildren)
        {
            child.Parent = this;
            child.ActualRect = NotShown;
        }
        LayoutChildren(ActualRect);
    }

    protected virtual void LayoutChildren(Rect area)
    {
        area = area.Shrink(Style.Get("", "pd-content", new Padding(0)));
        var horizontal = Style.Get("", "halign-content", HorizontalAlignment.Left);
        var vertical = Style.Get("", "valign-content", VerticalAlignment.Top);
        foreach (var child in VisibleChildren)
        {
            var width = child.WidthIn(area);
            child.Layout(area.Align(width, child.HeightIn(area with { Width = width }), horizontal, vertical));
        }
    }

    public int WidthIn(Rect area) => AutoWidth ? Math.Clamp(MeasureWidth(area.Width), 0, area.Width) : area.Width * Math.Clamp(PWidth, 0, 100) / 100;
    public int HeightIn(Rect area) => AutoHeight ? Math.Min(MeasureHeight(area.Width), area.Height) : area.Height * Math.Clamp(PHeight, 0, 100) / 100;

    public virtual void Draw(int deltaTicks, IDrawSurface surface) { }
    public virtual void Update(int deltaTicks) { }
    public virtual int MeasureWidth(int available) => VisibleChildren.Select(c => c.MeasureWidth(available)).DefaultIfEmpty(available).Max();
    public virtual int MeasureHeight(int width) => VisibleChildren.Select(c => c.MeasureHeight(width)).DefaultIfEmpty(1).Max();

    // A key goes from the root to the component with the focus (preview), to the component itself, and back to the root,
    // until one sets Handled. While nothing has the focus, everything visible gets it.
    public virtual void OnKeyPreview(KeyEvent keyEvent) { }
    public virtual void OnFocusedKeyPressed(KeyEvent keyEvent) { }
    public virtual void OnKeyPressed(KeyEvent keyEvent) { }
    // Goes from the component under the pointer to the root until one sets Handled. Who handles a press also gets the
    // dragging and the release after it.
    public virtual void OnMouse(MouseEvent mouseEvent) { }

    public virtual string? SelectedText => null;
    public virtual void Deselect() { }
}
