using Lantern.Tui.Eventing;
using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class Form(string id, string style, Func<IReadOnlyList<FormField>> source, Action<string> onError) : ListView(id, style)
{
    private const int Margin = 1;
    private const string Arrows = "◂ ▸";
    private IReadOnlyList<FormField> _fields = [];
    private List<string> _help = [];
    private FieldEditor? _editor;

    public int LabelWidth { get; set; } = 22;
    public override bool CanFocus => _editor == null;
    public override List<TuiComponent> VisibleChildren => _editor != null ? [_editor] : [];
    public override string StateSpecifier => States(ChildFocused, hovered: false);
    protected override string SelectedState => ChildFocused ? "selected" : "";

    protected override int ItemCount => _fields.Count;
    protected override int FooterRows => _help.Count + 1;
    private FormField SelectedField => _fields[SelectedItem];
    private int ValueWidth => ActualRect.Width - LabelWidth - 2 * Margin;

    public override void Update(int deltaTicks)
    {
        _fields = source();
        if (_fields.Count == 0) return;
        var nearest = Math.Clamp(SelectedItem, 0, _fields.Count - 1);
        if (nearest != SelectedItem) Select(nearest);
    }

    protected override bool UseKey(ConsoleKeyInfo key, int item)
    {
        var field = _fields[item];
        if (field.Step == null) return false;
        if (key.Key == ConsoleKey.LeftArrow) field.Step(-1);
        else if (key.Key == ConsoleKey.RightArrow) field.Step(1);
        else if (key.Key == ConsoleKey.Spacebar && field.Edit == null) field.Step(1);
        else return false;
        return true;
    }

    protected override bool Enter(int item)
    {
        var field = _fields[item];
        if (field.Edit != null) _editor = new FieldEditor(field, EditorStyle, onClosed: () => _editor = null, onError);
        else field.Step?.Invoke(1);
        return true;
    }

    private string EditorStyle
    {
        get
        {
            var background = Style.GetText("editor selected").Background;
            return background != null ? $"bg-{background}" : "";
        }
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        var clicked = mouseEvent.IsClick ? ItemAtPointer(mouseEvent.Y) : null;
        var isOnSelected = clicked != null && clicked == SelectedItem;
        if (clicked != null && !isOnSelected) _editor?.Save();

        var isStillEditing = _editor != null;
        if (isStillEditing) mouseEvent.Handled = mouseEvent.IsClick || mouseEvent.Action == MouseAction.Wheel;
        else if (isOnSelected && StepWithArrow(mouseEvent.X)) mouseEvent.Handled = true;
        else base.OnMouse(mouseEvent);
    }

    private bool StepWithArrow(int x)
    {
        var arrow = x - ArrowsColumn;
        if (SelectedField.Step == null || arrow < 0 || arrow >= Arrows.Length) return false;
        SelectedField.Step(arrow == Arrows.Length - 1 ? 1 : -1);
        return true;
    }

    private string ShownValue(FormField field) => Cells.Clip(field.Display(), ValueWidth);
    private int ArrowsColumn => LabelWidth + Cells.Of(ShownValue(SelectedField)) + 1;

    public override int MeasureWidth(int available) => available;

    public override int MeasureHeight(int width)
    {
        var fields = source();
        var longestHelp = fields.Select(f => WrapHelp(f, width).Count).DefaultIfEmpty(0).Max();
        return fields.Count + 1 + longestHelp;
    }

    private static List<string> WrapHelp(FormField field, int width) => TextLayout.Wrap(field.Help, width - 2 * Margin);

    protected override void LayoutChildren(Rect area)
    {
        _help = _fields.Count > 0 ? WrapHelp(SelectedField, area.Width) : [];
        base.LayoutChildren(area);
        _editor?.Layout(new Rect(area.X + LabelWidth, area.Y + PositionOf(SelectedItem), ValueWidth, 1));
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        base.Draw(deltaTicks, surface);
        if (!ChildFocused) return;
        for (var i = 0; i < _help.Count; i++) surface.DrawText(Margin, surface.Height - _help.Count + i, _help[i], "help");
    }

    protected override void DrawItem(IDrawSurface surface, int y, int item, int rowInItem, TextStyle style)
    {
        var field = _fields[item];
        var isSelected = item == SelectedItem && ChildFocused;
        surface.DrawText(Margin, y, field.Label, Style.GetText(isSelected ? "selected-label label" : "label", style));
        if (isSelected && _editor != null) return;
        surface.DrawText(LabelWidth, y, ShownValue(field), style);
        if (isSelected && field.Step != null) surface.DrawText(ArrowsColumn, y, Arrows, "arrows");
    }
}
