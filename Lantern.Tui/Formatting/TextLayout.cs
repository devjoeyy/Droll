using Lantern.Tui.Styling;
using System.Text;

namespace Lantern.Tui.Formatting;

public static class TextLayout
{
    private const int MinimumRoomNextToPrefix = 4;

    private readonly record struct Glyph(string Text, int Width, int Span)
    {
        public bool IsLineBreak => Text == "\n";
        public bool IsSpace => Text == " ";
    }

    private readonly record struct Row(int End, int Next);

    public static List<string> Wrap(string text, int width) =>
        width <= 0 ? [] : [.. Wrap([new TextSpan(text.ReplaceLineEndings("\n"))], width).Select(l => l.Text)];

    public static List<TextLine> Wrap(IReadOnlyList<TextSpan> spans, int width, IReadOnlyList<TextSpan>? first = null, IReadOnlyList<TextSpan>? rest = null, Color? fill = null, string? specifier = null, bool keepLastBreak = false)
    {
        first ??= [];
        var decoratedRest = (rest ?? first).Select(s => s with { Decoration = true }).ToList();
        if (rest == null) first = decoratedRest;

        var glyphs = GlyphsOf(spans);
        var lines = new List<TextLine>();
        var start = 0;
        string? continues = null;
        bool more;
        do
        {
            var prefix = lines.Count == 0 ? first : decoratedRest;
            var row = NextRow(glyphs, start, RoomNextTo(prefix, width));
            lines.Add(new TextLine([.. prefix, .. SpansOf(glyphs, start, row.End, spans)], fill) { Continues = continues, Specifier = specifier });
            continues = TextLostAtBreak(row, glyphs);
            start = row.Next;
            var endsWithBreak = row.Next > row.End;
            more = start < glyphs.Count || (keepLastBreak && endsWithBreak);
        } while (more);
        return lines;
    }

    private static int RoomNextTo(IReadOnlyList<TextSpan> prefix, int width) =>
        prefix.Count == 0 ? Math.Max(1, width) : Math.Max(MinimumRoomNextToPrefix, width - prefix.Sum(p => Cells.Of(p.Text)));

    private static Row NextRow(List<Glyph> glyphs, int start, int room)
    {
        var end = start;
        var used = 0;
        var lastSpace = -1;
        while (end < glyphs.Count && !glyphs[end].IsLineBreak && used + glyphs[end].Width <= room)
        {
            if (glyphs[end].IsSpace) lastSpace = end;
            used += glyphs[end].Width;
            end++;
        }
        var tooWideForAnyRow = end == start && end < glyphs.Count && !glyphs[end].IsLineBreak;
        if (tooWideForAnyRow) end++;

        if (end == glyphs.Count) return new Row(end, end);
        if (glyphs[end].IsLineBreak || glyphs[end].IsSpace) return new Row(end, end + 1);
        return lastSpace > start ? new Row(lastSpace, lastSpace + 1) : new Row(end, end);
    }

    private static string? TextLostAtBreak(Row row, List<Glyph> glyphs)
    {
        if (row.Next == row.End) return "";
        return glyphs[row.End].IsSpace ? " " : null;
    }

    private static List<Glyph> GlyphsOf(IReadOnlyList<TextSpan> spans)
    {
        var glyphs = new List<Glyph>();
        for (var i = 0; i < spans.Count; i++)
        {
            if (Cells.IsPlain(spans[i].Text)) foreach (var c in spans[i].Text) glyphs.Add(new Glyph(c.ToString(), 1, i));
            else foreach (var rune in spans[i].Text.EnumerateRunes()) glyphs.Add(new Glyph(rune.ToString(), Cells.Of(rune), i));
        }
        return glyphs;
    }

    private static IEnumerable<TextSpan> SpansOf(List<Glyph> glyphs, int start, int end, IReadOnlyList<TextSpan> spans)
    {
        var text = new StringBuilder();
        for (var i = start; i < end; i++)
        {
            text.Append(glyphs[i].Text);
            if (i + 1 < end && glyphs[i + 1].Span == glyphs[i].Span) continue;
            yield return spans[glyphs[i].Span] with { Text = text.ToString(), Full = null };
            text.Clear();
        }
    }
}
