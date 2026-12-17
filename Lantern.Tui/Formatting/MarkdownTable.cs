using Lantern.Tui.Styling;
using System.Text.RegularExpressions;

namespace Lantern.Tui.Formatting;

internal static partial class MarkdownTable
{
    private const string Separator = " │ ";
    private const int NarrowestColumn = 4;

    [GeneratedRegex(@"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$")]
    private static partial Regex RuleBelowHeader { get; }

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellSeparator { get; }

    public static bool StartsWith(string line, string lineBelow) => line.Contains('|') && lineBelow.Contains('-') && RuleBelowHeader.IsMatch(lineBelow);

    public static List<string> Cells(string line) => [.. CellSeparator.Split(line.Trim().Trim('|')).Select(c => c.Trim().Replace("\\|", "|"))];

    public static IEnumerable<TextLine> Render(List<List<string>> rows, int width, MarkdownStyle style)
    {
        var columns = rows.Max(r => r.Count);
        var cells = rows.Select((row, y) => FormatRow(row, columns, style, y == 0 ? style.Heading : default)).ToList();
        var widths = ColumnWidths(cells, columns, width);
        for (var y = 0; y < cells.Count; y++)
        {
            foreach (var line in WrapRow(cells[y], widths, style)) yield return line;
            if (y == 0) yield return TextLine.Decor(string.Join("─┼─", widths.Select(w => new string('─', w))), style.Line.Foreground);
        }
    }

    private static List<List<TextSpan>> FormatRow(List<string> row, int columns, MarkdownStyle style, TextStyle around)
    {
        var missing = Enumerable.Repeat("", columns - row.Count);
        return [.. row.Concat(missing).Select(cell => MarkdownInline.Spans(cell, style, around))];
    }

    private static int[] ColumnWidths(List<List<List<TextSpan>>> rows, int columns, int width)
    {
        var widths = Enumerable.Range(0, columns).Select(x => Math.Max(1, rows.Max(r => WidthOf(r[x])))).ToArray();
        var room = Math.Max(columns * NarrowestColumn, width - (columns - 1) * Separator.Length);
        while (widths.Sum() > room)
        {
            var widest = Array.IndexOf(widths, widths.Max());
            widths[widest]--;
        }
        return widths;
    }

    private static int WidthOf(List<TextSpan> cell) => cell.Sum(s => Formatting.Cells.Of(s.Text));

    private static IEnumerable<TextLine> WrapRow(List<List<TextSpan>> row, int[] widths, MarkdownStyle style)
    {
        var wrapped = row.Select((cell, x) => TextLayout.Wrap(cell, widths[x])).ToList();
        var height = wrapped.Max(w => w.Count);
        for (var y = 0; y < height; y++)
        {
            var spans = new List<TextSpan>();
            for (var x = 0; x < wrapped.Count; x++)
            {
                var part = y < wrapped[x].Count ? wrapped[x][y] : TextLine.Empty;
                spans.AddRange(part.Spans);
                if (x == wrapped.Count - 1) continue;
                spans.Add(new TextSpan(new string(' ', Math.Max(0, widths[x] - part.Width))));
                spans.Add(new TextSpan(Separator, style.Line));
            }
            yield return new TextLine(spans);
        }
    }
}
