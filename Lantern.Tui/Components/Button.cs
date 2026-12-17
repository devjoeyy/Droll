namespace Lantern.Tui.Components;

public class Button : ButtonBase
{
    public Button() { }
    public Button(string id, string style = "") : base(id, style) { }

    public Action? Command { get; set; }
    protected override void Press() => Command?.Invoke();
}
