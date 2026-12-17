using Lantern.Tui.Styling;
using System.Text.RegularExpressions;

namespace Lantern.Tui.Formatting;

public partial class MarkdownRenderer
{
    private const int LongestRule = 60;

    [GeneratedRegex(@"^(\s*)([-*+]|\d{1,3}[.)])\s+(.*)$")]
    private static partial Regex ListItem { get; }

    [GeneratedRegex(@"^(#{1,6})\s+(.*?)\s*#*$")]
    private static partial Regex Heading { get; }

    [GeneratedRegex(@"^\s*([-*_])(\s*\1){2,}\s*$")]
    private static partial Regex Rule { get; }

    [GeneratedRegex(@"^(\s*)(```+|~~~+)\s*([^\s`]*)")]
    private static partial Regex Fence { get; }

    private readonly string[] _source;
    private readonly int _width;
    private readonly MarkdownStyle _style;
    private readonly List<TextLine> _lines = [];
    private int _nextLine;

    private MarkdownRenderer(string[] source, int width, MarkdownStyle style)
    {
        _source = source;
        _width = width;
        _style = style;
    }

    public static List<TextLine> Render(string text, int width, MarkdownStyle? style = null)
    {
        var renderer = new MarkdownRenderer(Cells.Clean(text).Split('\n'), width, style ?? MarkdownStyle.Default);
        while (renderer._nextLine < renderer._source.Length) renderer.AddBlock();
        renderer.RemoveEmptyLinesAtEnd();
        return renderer._lines;
    }

    private void AddBlock()
    {
        var line = _source[_nextLine++].TrimEnd();
        var fence = Fence.Match(line);
        var heading = Heading.Match(line);
        var item = ListItem.Match(line);
        if (line.Length == 0) AddGap();
        else if (fence.Success) AddCode(fence);
        else if (heading.Success) AddHeading(heading);
        else if (Rule.IsMatch(line)) _lines.Add(TextLine.Decor(new string('─', Math.Min(_width, LongestRule)), _style.Line.Foreground));
        else if (_nextLine < _source.Length && MarkdownTable.StartsWith(line, _source[_nextLine])) AddTable(line);
        else if (line.TrimStart().StartsWith('>')) AddQuote(line);
        else if (item.Success) AddListItem(item);
        else _lines.AddRange(TextLayout.Wrap(MarkdownInline.Spans(line, _style), _width));
    }

    private void AddGap()
    {
        if (_lines.Count > 0 && _lines[^1].Spans.Count > 0) _lines.Add(TextLine.Empty);
    }

    private void AddHeading(Match heading)
    {
        AddGap();
        var level = heading.Groups[1].Length;
        var text = MarkdownInline.Spans(heading.Groups[2].Value, _style, level <= 2 ? _style.Heading : _style.Subheading);
        _lines.AddRange(TextLayout.Wrap(text, _width));
    }

    private void AddQuote(string line)
    {
        var text = line.TrimStart()[1..].TrimStart();
        _lines.AddRange(TextLayout.Wrap(MarkdownInline.Spans(text, _style, _style.Quote), _width, [new TextSpan("▎ ", _style.Line)]));
    }

    private void AddListItem(Match item)
    {
        var indent = new string(' ', Math.Min(item.Groups[1].Length, _width / 3));
        var bullet = item.Groups[2].Value;
        var text = item.Groups[3].Value;
        var isTask = text.StartsWith("[ ] ") || text.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase);

        var mark = "•";
        if (isTask)
        {
            mark = text.StartsWith("[ ] ") ? "☐" : "☑";
            text = text[4..];
        }
        else if (char.IsDigit(bullet[0])) mark = bullet;

        var first = new TextSpan($"{indent}{mark} ", _style.Marker);
        var rest = new TextSpan(new string(' ', first.Text.Length));
        _lines.AddRange(TextLayout.Wrap(MarkdownInline.Spans(text, _style), _width, [first], [rest]));
    }

    private void AddTable(string header)
    {
        var rows = new List<List<string>> { MarkdownTable.Cells(header) };
        _nextLine++;
        while (_nextLine < _source.Length && _source[_nextLine].Contains('|')) rows.Add(MarkdownTable.Cells(_source[_nextLine++]));
        _lines.AddRange(MarkdownTable.Render(rows, _width, _style));
    }

    private void AddCode(Match fence)
    {
        var indent = fence.Groups[1].Length;
        var mark = fence.Groups[2].Value;
        var language = fence.Groups[3].Value;
        var code = new List<string>();
        while (_nextLine < _source.Length && !IsFenceEnd(_source[_nextLine], mark)) code.Add(WithoutIndent(_source[_nextLine++], indent));
        _nextLine++;

        var fill = _style.CodeBlock.Background;
        if (language.Length > 0) _lines.Add(new TextLine([new TextSpan($" {language}", _style.Comment with { Weight = null })], fill) { Decoration = true });
        foreach (var line in SyntaxHighlighter.Colorize(code, language, _style)) _lines.AddRange(TextLayout.Wrap(line, _width, [new TextSpan(" ")], fill: fill));
    }

    private static bool IsFenceEnd(string line, string mark)
    {
        var trimmed = line.Trim();
        return trimmed.StartsWith(mark) && trimmed.Trim(mark[0]).Length == 0;
    }

    private static string WithoutIndent(string line, int indent)
    {
        var ownIndent = line.Length - line.TrimStart().Length;
        return line[Math.Min(indent, ownIndent)..];
    }

    private void RemoveEmptyLinesAtEnd()
    {
        while (_lines.Count > 0 && _lines[^1].Spans.Count == 0) _lines.RemoveAt(_lines.Count - 1);
    }
}
