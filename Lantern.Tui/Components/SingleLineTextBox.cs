using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;

namespace Lantern.Tui.Components;

public class SingleLineTextBox : TextBoxBase
{
    private readonly ScrollPosition _scroll = new();

    public SingleLineTextBox() { }
    public SingleLineTextBox(string id, string style = "") : base(id, style) { }

    protected override Point Scrolled => new(_scroll.Offset, 0);

    protected override List<TextLine> RowsOf(string text, int width) => [new TextLine([new TextSpan(text)])];

    protected override void LayoutChildren(Rect area)
    {
        var map = Rows(area.Width).Map;
        _scroll.Resize(map[Text.Length].Column + RoomForCursor, area.Width);
        _scroll.Show(map[Cursor].Column, Math.Max(RoomForCursor, map[Cursor].Width));
    }

    public override void Insert(string text) => base.Insert(text.ReplaceLineEndings("\n").Trim('\n').Replace('\n', ' '));
}
