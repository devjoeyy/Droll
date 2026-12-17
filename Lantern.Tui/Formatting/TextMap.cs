using System.Text;

namespace Lantern.Tui.Formatting;

internal class TextMap
{
    public readonly record struct Place(int Row, int Column, int Width);

    private readonly List<Place> _places = [];

    public TextMap(IReadOnlyList<TextLine> lines, int indent)
    {
        var text = new StringBuilder();
        var end = new Place(0, indent, 0);
        void Add(string what, Place place)
        {
            text.Append(what);
            for (var i = 0; i < what.Length; i++) _places.Add(place);
        }

        var first = true;
        for (var row = 0; row < lines.Count; row++)
        {
            if (lines[row].Decoration) continue;
            if (!first) Add(lines[row].Continues ?? "\n", end);
            first = false;
            var column = indent;
            var empty = true;
            end = new Place(row, column, 0);
            foreach (var span in lines[row].Spans)
            {
                if (span.Decoration)
                {
                    column += Cells.Of(span.Text);
                    if (empty) end = new Place(row, column, 0);
                    continue;
                }
                var shown = span.Full == null ? span.Text : span.Text[..^1];
                foreach (var rune in shown.EnumerateRunes())
                {
                    var width = Cells.Of(rune);
                    var isAccent = width == 0 && !empty;
                    Add(rune.ToString(), isAccent ? _places[^1] : new Place(row, column, width));
                    column += width;
                    empty = false;
                }
                if (span.Full != null)
                {
                    var ellipsis = new Place(row, column++, 1);
                    Add(span.Full[shown.Length..], ellipsis);
                }
                empty &= span.Full == null;
                end = new Place(row, column, 0);
            }
        }
        _places.Add(end);
        Text = text.ToString();
    }

    public string Text { get; }
    public Place this[int index] => _places[index];

    public string Slice(TextRange range) => Text[Math.Min(range.Start, Text.Length)..Math.Min(range.End, Text.Length)];

    public int IndexAt(int column, int row, out bool onText)
    {
        onText = false;
        var start = First(p => p.Row >= row);
        if (start == _places.Count) return Text.Length;
        if (_places[start].Row > row || column < _places[start].Column) return start;
        var index = First(p => p.Row > row || (p.Row == row && p.Column > column)) - 1;
        while (index > start && _places[index - 1] == _places[index]) index--;
        var place = _places[index];
        if (place.Width > 0 && column >= place.Column + place.Width) return Next(index);
        onText = place.Width > 0;
        return index;
    }

    public int IndexInRow(int column, int row)
    {
        var index = IndexAt(column, row, out _);
        return _places[index].Row > row ? Previous(index) : index;
    }

    private int First(Predicate<Place> match)
    {
        var (low, high) = (0, _places.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (match(_places[middle])) high = middle;
            else low = middle + 1;
        }
        return low;
    }

    public int Next(int index)
    {
        if (index >= Text.Length) return Text.Length;
        var place = _places[index++];
        while (index < Text.Length && _places[index] == place) index++;
        return index;
    }

    public int Previous(int index)
    {
        if (index == 0) return 0;
        var place = _places[--index];
        while (index > 0 && _places[index - 1] == place) index--;
        return index;
    }

    public TextRange SelectedByClicks(int index, bool onText, int clicks) => clicks switch
    {
        >= 3 => Words.LineAt(Text, index),
        _ when !onText => new TextRange(index, index),
        2 => Words.WordAt(Text, index),
        _ => new TextRange(index, Next(index))
    };
}
