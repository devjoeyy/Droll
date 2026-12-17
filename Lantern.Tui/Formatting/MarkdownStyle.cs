using Lantern.Tui.Styling;

namespace Lantern.Tui.Formatting;

public record MarkdownStyle
{
    public static readonly MarkdownStyle Default = new();

    public TextStyle Heading { get; init; } = Colored("#ffd75f").With(TextWeight.Bold);
    public TextStyle Subheading { get; init; } = Colored("#87d7ff").With(TextWeight.Bold);
    public TextStyle Bold { get; init; } = new TextStyle().With(TextWeight.Bold);
    public TextStyle Italic { get; init; } = new TextStyle().With(TextWeight.Italic);
    public TextStyle Strikethrough { get; init; } = Colored("#808080").With(TextWeight.Strikethrough);
    public TextStyle Code { get; init; } = Colored("#87d7ff") with { Background = Color.Parse("#262626") };
    public TextStyle Link { get; init; } = Colored("#87d7ff").With(TextWeight.Underline);
    public TextStyle Url { get; init; } = Colored("#808080");
    public TextStyle Quote { get; init; } = Colored("#a0a0a0").With(TextWeight.Italic);
    public TextStyle Marker { get; init; } = Colored("#ffd75f");
    public TextStyle Line { get; init; } = Colored("#606060");
    public TextStyle CodeBlock { get; init; } = new(Background: Color.Parse("#1c1c1c"));

    public TextStyle Keyword { get; init; } = Colored("#ff9e64");
    public TextStyle String { get; init; } = Colored("#a5d6a0");
    public TextStyle Number { get; init; } = Colored("#d7afff");
    public TextStyle Comment { get; init; } = Colored("#808080").With(TextWeight.Italic);
    public TextStyle Type { get; init; } = Colored("#87d7ff");
    public TextStyle Added { get; init; } = Colored("#87d787");
    public TextStyle Removed { get; init; } = Colored("#ff8787");

    private static TextStyle Colored(string color) => new(Color.Parse(color));

    public static MarkdownStyle From(DrawStyle style) => new()
    {
        Heading = style.GetText("heading", Default.Heading),
        Subheading = style.GetText("subheading", Default.Subheading),
        Bold = style.GetText("bold", Default.Bold),
        Italic = style.GetText("italic", Default.Italic),
        Strikethrough = style.GetText("strikethrough", Default.Strikethrough),
        Code = style.GetText("code", Default.Code),
        Link = style.GetText("link", Default.Link),
        Url = style.GetText("url", Default.Url),
        Quote = style.GetText("quote", Default.Quote),
        Marker = style.GetText("marker", Default.Marker),
        Line = style.GetText("line", Default.Line),
        CodeBlock = style.GetText("codeblock", Default.CodeBlock),
        Keyword = style.GetText("keyword", Default.Keyword),
        String = style.GetText("string", Default.String),
        Number = style.GetText("number", Default.Number),
        Comment = style.GetText("comment", Default.Comment),
        Type = style.GetText("type", Default.Type),
        Added = style.GetText("added", Default.Added),
        Removed = style.GetText("removed", Default.Removed),
    };
}
