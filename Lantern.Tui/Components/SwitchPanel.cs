namespace Lantern.Tui.Components;

public class SwitchPanel : TuiComponent
{
    private TuiComponent? _switchedTo;

    public SwitchPanel() { }
    public SwitchPanel(string id, string style = "") : base(id, style) { }

    public List<TuiComponent> Children { get; } = [];
    public TuiComponent? Active => _switchedTo != null && Children.Contains(_switchedTo) ? _switchedTo : Children.FirstOrDefault();
    public override List<TuiComponent> VisibleChildren => Active != null ? [Active] : [];

    public TuiComponent? Switch(string componentId)
    {
        var child = Children.Find(c => c.Id == componentId);
        if (child != null) _switchedTo = child;
        return child;
    }
}
