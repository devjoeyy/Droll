using Lantern.Tui.Formatting;
using System.Text;

namespace Lantern.Tui.Components;

public class Markdown : LineView
{
    private readonly StringBuilder _text = new();

    public Markdown() { }
    public Markdown(string id, string style = "") : base(id, style) { }

    public string Text
    {
        get => _text.ToString();
        set
        {
            _text.Clear();
            Append(value);
        }
    }

    public void Append(string text)
    {
        _text.Append(text);
        Invalidate();
    }

    protected override IEnumerable<TextLine> Render(int width) => MarkdownRenderer.Render(Text, width, MarkdownStyle.From(Style));
}
