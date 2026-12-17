using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class Checkbox : ButtonBase
{
    private record Marks(string Checked, string Empty);

    public Checkbox() { }
    public Checkbox(string id, string style = "") : base(id, style) { }

    public bool IsChecked { get; set; }
    public Action<bool>? OnToggled { get; set; }

    protected override void Press()
    {
        IsChecked = !IsChecked;
        OnToggled?.Invoke(IsChecked);
    }

    protected override string ShownText => $"{(IsChecked ? MarksFromStyle.Checked : MarksFromStyle.Empty)} {Text}";

    private Marks MarksFromStyle => Style.Get(StateSpecifier, "checkbox", CheckboxStyle.Ascii) switch
    {
        CheckboxStyle.Check => new("[✓]", "[ ]"),
        CheckboxStyle.Square => new("■", "□"),
        CheckboxStyle.Circle => new("●", "○"),
        CheckboxStyle.Toggle => new("[ON ]", "[OFF]"),
        _ => new("[X]", "[ ]")
    };
}
