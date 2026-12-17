using System.Text.RegularExpressions;

namespace Lantern.Tui.Formatting;

public static class SyntaxHighlighter
{
    private const string Words =
        "abstract and as async await base bool boolean break byte case catch char class const continue def default defer del delete do double elif else end enum except export extends extern false False final finally fixed float fn for foreach from func function get global go goto if impl implements import in init int interface internal is lambda let local long loop match mod module mut namespace new nil none None not null nullptr object of operator or out override package params pass private protected pub public raise readonly record ref required return sealed self set short sizeof static string struct super switch template then this throw throws trait true True try type typedef typeof uint union unsafe unsigned use using var virtual void volatile when where while with yield";
    private const string SqlWords =
        "select from where insert into values update set delete create table alter drop index join left right inner outer on group by order having limit offset and or not null is as distinct union all primary key foreign references default begin commit rollback case when then else end exists in like between";
    private const string ShellWords = "if then else elif fi for while do done case esac function return exit export set unset param foreach begin process";

    private record Language(Regex Pattern, HashSet<string> Keywords, string? BlockStart = null, string? BlockEnd = null);

    private const string Strings = """(?<s>"(?:\\.|[^"\\])*"?|'(?:\\.|[^'\\])*'?|`(?:\\.|[^`\\])*`?)""";
    private const string Rest = @"|(?<n>\b(?:0[xX][0-9a-fA-F_]+|\d[\d_]*(?:\.\d+)?(?:[eE][-+]?\d+)?)\w*\b)|(?<w>[A-Za-z_@$][\w$]*)";

    private static readonly Language CLike = Create(@"(?<c>//.*)|", Words, "/*", "*/");
    private static readonly Language Hash = Create(@"(?<c>(?<![\w$&{])#.*)|", Words);
    private static readonly Language Shell = Create(@"(?<c>(?<![\w$&{])#.*)|", ShellWords);
    private static readonly Language Sql = Create(@"(?<c>--.*)|", SqlWords, "/*", "*/", ignoreCase: true);
    private static readonly Language Markup = new(new Regex("(?<w></?[\\w:.-]+|/?>)|(?<s>\"[^\"]*\")"), [], "<!--", "-->");
    private static readonly Language Data = Create(@"(?<c>(?<![\w""':])(?:#|//).*)|", "true false null yes no");

    private static Language Create(string comment, string words, string? start = null, string? end = null, bool ignoreCase = false) =>
        new(new Regex(comment + Strings + Rest), new HashSet<string>(words.Split(' '), ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal), start, end);

    private static Language? Find(string name) => name.Trim().TrimStart('.').ToLowerInvariant() switch
    {
        "cs" or "csharp" or "c#" or "c" or "h" or "cpp" or "c++" or "hpp" or "cc" or "java" or "js" or "javascript" or "jsx" or "mjs" or "ts" or "typescript" or "tsx" or "go" or "golang" or "rs" or "rust"
            or "kt" or "kotlin" or "swift" or "php" or "scala" or "dart" or "css" or "scss" or "zig" => CLike,
        "py" or "python" or "rb" or "ruby" or "r" or "pl" or "perl" or "ex" or "elixir" or "nim" => Hash,
        "sh" or "bash" or "shell" or "zsh" or "console" or "ps1" or "powershell" or "bat" or "cmd" or "dockerfile" or "makefile" => Shell,
        "sql" or "lua" => Sql,
        "html" or "xml" or "xaml" or "csproj" or "props" or "targets" or "slnx" or "svg" or "vue" or "cshtml" or "razor" => Markup,
        "json" or "jsonc" or "yaml" or "yml" or "toml" or "ini" or "cfg" or "env" => Data,
        _ => null
    };

    public static string LanguageOf(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Length > 1 ? extension[1..] : Path.GetFileName(path);
    }

    public static List<List<TextSpan>> Colorize(IEnumerable<string> lines, string languageName, MarkdownStyle style)
    {
        if (languageName == "diff") return [.. lines.Select(l => new List<TextSpan> { new(l, l.StartsWith('+') ? style.Added : l.StartsWith('-') ? style.Removed : l.StartsWith("@@") ? style.Type : default) })];
        var language = Find(languageName);
        var result = new List<List<TextSpan>>();
        var inBlock = false;
        foreach (var line in lines)
        {
            if (language == null || line.Length > 2000) result.Add([new TextSpan(line)]);
            else result.Add(ColorizeLine(line, language, style, ref inBlock));
        }
        return result;
    }

    private static List<TextSpan> ColorizeLine(string line, Language language, MarkdownStyle style, ref bool inBlock)
    {
        var spans = new List<TextSpan>();
        var position = 0;
        while (position < line.Length)
        {
            if (inBlock)
            {
                var end = line.IndexOf(language.BlockEnd!, position, StringComparison.Ordinal);
                inBlock = end < 0;
                end = end < 0 ? line.Length : end + language.BlockEnd!.Length;
                spans.Add(new TextSpan(line[position..end], style.Comment));
                position = end;
                continue;
            }
            var match = language.Pattern.Match(line, position);
            var block = language.BlockStart == null ? -1 : line.IndexOf(language.BlockStart, position, StringComparison.Ordinal);
            if (block >= 0 && (!match.Success || block <= match.Index))
            {
                if (block > position) spans.Add(new TextSpan(line[position..block]));
                spans.Add(new TextSpan(language.BlockStart!, style.Comment));
                position = block + language.BlockStart!.Length;
                inBlock = true;
                continue;
            }
            if (!match.Success || match.Length == 0)
            {
                spans.Add(new TextSpan(line[position..]));
                break;
            }
            if (match.Index > position) spans.Add(new TextSpan(line[position..match.Index]));
            spans.Add(Color(match, language, style));
            position = match.Index + match.Length;
        }
        return spans;
    }

    private static TextSpan Color(Match match, Language language, MarkdownStyle style)
    {
        if (match.Groups["c"].Success) return new TextSpan(match.Value, style.Comment);
        if (match.Groups["s"].Success) return new TextSpan(match.Value, style.String);
        if (match.Groups["n"].Success) return new TextSpan(match.Value, style.Number);
        if (language == Markup) return new TextSpan(match.Value, style.Type);
        if (language.Keywords.Contains(match.Value)) return new TextSpan(match.Value, style.Keyword);
        return new TextSpan(match.Value, language != Shell && char.IsUpper(match.Value[0]) && match.Value.Any(char.IsLower) ? style.Type : default);
    }
}
