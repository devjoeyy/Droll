using Lantern.Tui.Formatting;

namespace Lantern.Tui.Components;

public class Label : LineView
{
    private string _text = "";
    public Label() { }
    public Label(string id, string style = "") : base(id, style) { }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            Invalidate();
        }
    }

    protected override IEnumerable<TextLine> Render(int width) => TextLayout.Wrap([new TextSpan(_text.ReplaceLineEndings("\n"))], width);
}
