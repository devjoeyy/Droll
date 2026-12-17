using Lantern.Tui.Eventing;
using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class TabBar(string id, string style, params string[] titles) : TuiComponent(id, style)
{
    public override string StateSpecifier => States(Focused, hovered: false);
    public int Selected { get; set; }
    public Action<int>? OnSelected { get; set; }
    public bool ShowNumbers { get; set; }

    private string Number(int index) => ShowNumbers ? $" {index + 1}" : "";
    private string Title(int index) => $" {titles[index]} ";

    public override int MeasureWidth(int available) => Enumerable.Range(0, titles.Length).Sum(i => Cells.Of(Number(i) + Title(i)));

    private int TabAt(int x)
    {
        var end = 0;
        for (var i = 0; i < titles.Length; i++)
        {
            end += Cells.Of(Number(i) + Title(i));
            if (x < end) return i;
        }
        return -1;
    }

    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var hovered = Pointer != null ? TabAt(Pointer.Value.X) : -1;
        var x = 0;
        for (var i = 0; i < titles.Length; i++)
        {
            var style = i == Selected ? Style.GetText("active") : i == hovered ? Style.GetText("hover") : default;
            x = surface.DrawText(x, 0, Number(i), Style.GetText(i == Selected ? "active-number number" : "number", style));
            x = surface.DrawText(x, 0, Title(i), style);
        }
    }

    public override void OnMouse(MouseEvent mouseEvent)
    {
        var tab = TabAt(mouseEvent.X);
        if (!mouseEvent.IsClick || tab < 0) return;
        Select(tab);
        mouseEvent.Handled = true;
    }

    public bool TrySelect(ConsoleKeyInfo key)
    {
        var isDigit = key.KeyChar is >= '1' and <= '9';
        var isFunctionKey = key.Key is >= ConsoleKey.F1 and <= ConsoleKey.F12;
        if (!isDigit && !isFunctionKey) return false;
        var tab = isDigit ? key.KeyChar - '1' : key.Key - ConsoleKey.F1;
        if (tab >= titles.Length) return false;
        Select(tab);
        return true;
    }

    private void Select(int tab)
    {
        Selected = tab;
        OnSelected?.Invoke(tab);
    }
}
