using Lantern.Tui.Styling;
using System.Text;
using System.Text.RegularExpressions;

namespace Lantern.Tui.Formatting;

internal static partial class MarkdownInline
{
    [GeneratedRegex(@"(?<code>`+)(?<codetext>.+?)\k<code>(?!`)|\*\*\*(?<both>\S(?:.*?\S)?)\*\*\*|\*\*(?<bold>\S(?:.*?\S)?)\*\*|(?<!\w)__(?<bold>\S(?:.*?\S)?)__(?!\w)|\*(?<italic>[^\s*](?:[^*]*[^\s*])?)\*|(?<!\w)_(?<italic>[^\s_](?:[^_]*[^\s_])?)_(?!\w)|~~(?<strike>.+?)~~|!?\[(?<link>[^\]]+)\]\((?<url>[^)\s]+)[^)]*\)")]
    private static partial Regex Inline { get; }

    public static List<TextSpan> Spans(string text, MarkdownStyle style, TextStyle around = default)
    {
        TextStyle Inside(TextStyle part) => new(around.Foreground ?? part.Foreground, part.Background ?? around.Background, (around.Weight ?? TextWeight.Normal) | (part.Weight ?? TextWeight.Normal));
        var spans = new List<TextSpan>();
        var position = 0;
        foreach (Match match in Inline.Matches(text))
        {
            if (match.Index > position) spans.Add(new TextSpan(Unescape(text[position..match.Index]), around));
            position = match.Index + match.Length;
            if (match.Groups["codetext"].Success) spans.Add(new TextSpan(match.Groups["codetext"].Value, style.Code.With(around.Weight ?? TextWeight.Normal)));
            else if (match.Groups["both"].Success) spans.AddRange(Spans(match.Groups["both"].Value, style, Inside(style.Bold).With(TextWeight.Italic)));
            else if (match.Groups["bold"].Success) spans.AddRange(Spans(match.Groups["bold"].Value, style, Inside(style.Bold)));
            else if (match.Groups["italic"].Success) spans.AddRange(Spans(match.Groups["italic"].Value, style, Inside(style.Italic)));
            else if (match.Groups["strike"].Success) spans.Add(new TextSpan(match.Groups["strike"].Value, style.Strikethrough));
            else
            {
                var (label, url) = (match.Groups["link"].Value, match.Groups["url"].Value);
                spans.Add(new TextSpan(label, style.Link));
                if (url != label && url.Contains("://")) spans.Add(new TextSpan($" ({url})", style.Url));
            }
        }
        if (position < text.Length) spans.Add(new TextSpan(Unescape(text[position..]), around));
        return spans;
    }

    private static string Unescape(string text)
    {
        if (!text.Contains('\\')) return text;
        var result = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && "*_`~[]#|".Contains(text[i + 1])) i++;
            result.Append(text[i]);
        }
        return result.ToString();
    }
}
