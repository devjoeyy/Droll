using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Droll.Client.Tools;

public partial class EditFileTool(Workspace workspace, FileHistory history) : Tool
{
    public override string Name => "edit_file";
    public override string Description => "Replaces text in a file. old_text must appear exactly once, so include enough lines around the change.";
    public override ToolKind Kind => ToolKind.Edit;
    public override JsonObject Parameters { get; } = Schema("path old_text new_text",
        ("path", "string", "File to change"),
        ("old_text", "string", "Text to replace, copied exactly from the file without line numbers"),
        ("new_text", "string", "Text to put in its place"),
        ("replace_all", "boolean", "Replace every place instead of one"));

    public override (string, string) Describe(ToolArguments a) => ("Edit", a.Text("path") ?? "");

    public override async Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var path = workspace.Resolve(a.Required("path"), forWriting: true);
        var shown = workspace.Relative(path);
        var file = await FileText.ReadAsync(path, shown, token);
        var after = Replace(file.Text, a.Required("old_text").Replace("\r\n", "\n"), a.Required("new_text").Replace("\r\n", "\n"), a.Flag("replace_all"));
        return EditPlan.Create(history, path, shown, file, after, "changed");
    }

    [GeneratedRegex(@"^\s*\d+\|")]
    private static partial Regex LineNumber { get; }

    internal static string Replace(string text, string from, string to, bool all)
    {
        if (from.Length == 0) throw new ToolException("old_text is empty. Use write_file to create a file.");
        if (from == to) throw new ToolException("old_text and new_text are the same.");
        if (Find(text, from) == 0 && from.Split('\n').All(l => l.Length == 0 || LineNumber.IsMatch(l)))
        {
            from = StripNumbers(from);
            to = StripNumbers(to);
        }

        var count = Find(text, from);
        if (count == 0)
        {
            var similar = FindLines(text, from, l => l.TrimEnd());
            var exactIndent = similar.Count > 0;
            if (!exactIndent) similar = FindLines(text, from, l => l.Trim());
            if (similar.Count == 1 && exactIndent) return text[..similar[0].Start] + to + (from.EndsWith('\n') && !to.EndsWith('\n') ? "\n" : "") + text[similar[0].End..];
            if (similar.Count > 0) throw new ToolException($"old_text does not match, the spaces are different. The file has:\n{text[similar[0].Start..similar[0].End]}");
            throw new ToolException($"old_text was not found in the file.{Hint(text, from)}");
        }
        if (count > 1 && !all) throw new ToolException($"old_text appears {count} times. Include more lines around the change, or set replace_all.");
        return all ? text.Replace(from, to) : text.Remove(text.IndexOf(from, StringComparison.Ordinal), from.Length).Insert(text.IndexOf(from, StringComparison.Ordinal), to);
    }

    private static string StripNumbers(string text) => string.Join('\n', text.Split('\n').Select(l => LineNumber.Replace(l, "")));

    private static int Find(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) count++;
        return count;
    }

    private static List<(int Start, int End)> FindLines(string text, string part, Func<string, string> normal)
    {
        var wanted = (part.EndsWith('\n') ? part[..^1] : part).Split('\n').Select(normal).ToArray();
        var lines = text.Split('\n');
        var found = new List<(int, int)>();
        if (wanted.All(w => w.Trim().Length == 0)) return found;
        var start = 0;
        for (var i = 0; i + wanted.Length <= lines.Length; i++)
        {
            if (wanted.Select((w, j) => normal(lines[i + j]) == w).All(same => same))
            {
                var end = start + lines.Skip(i).Take(wanted.Length).Sum(l => l.Length + 1) - 1;
                if (part.EndsWith('\n') && end < text.Length) end++;
                found.Add((start, end));
            }
            start += lines[i].Length + 1;
        }
        return found;
    }

    private static string Hint(string text, string from)
    {
        var first = from.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 3);
        var lines = text.Split('\n');
        var at = first == null ? -1 : Array.FindIndex(lines, l => l.Trim() == first);
        if (at < 0) return " Read the file again and copy the text exactly.";
        return $" Around line {at + 1} the file has:\n{string.Join('\n', lines.Skip(at).Take(Math.Min(12, from.Split('\n').Length + 2)))}";
    }
}

public class WriteFileTool(Workspace workspace, FileHistory history) : Tool
{
    public override string Name => "write_file";
    public override string Description => "Creates a file, or replaces all of its content. Use edit_file for changes to existing files.";
    public override ToolKind Kind => ToolKind.Edit;
    public override JsonObject Parameters { get; } = Schema("path content",
        ("path", "string", "File to write"),
        ("content", "string", "The whole new content"));

    public override (string, string) Describe(ToolArguments a) => ("Write", a.Text("path") ?? "");

    public override async Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var path = workspace.Resolve(a.Required("path"), forWriting: true);
        var shown = workspace.Relative(path);
        var exists = File.Exists(path);
        var file = exists || Directory.Exists(path) ? await FileText.ReadAsync(path, shown, token) : FileText.New;
        var content = a.Required("content").Replace("\r\n", "\n");
        if (exists && file.Text == content) throw new ToolException("The file already has exactly this content.");
        return EditPlan.Create(history, path, shown, file, content, exists ? "replaced" : "created");
    }
}

internal static class EditPlan
{
    public static ToolPlan Create(FileHistory history, string path, string shown, FileText file, string after, string what)
    {
        var diff = Diff.Create(shown, file.Text, after);
        var expected = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
        return new ToolPlan(async (_, token) =>
        {
            if ((File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue) != expected) throw new ToolException("The file was changed by somebody else in the meantime. Read it again.");
            await history.WriteAsync(path, file.Encode(after), token);
            return new ToolResult($"{shown} was {what} ({diff.Added} lines added, {diff.Removed} removed).", $"+{diff.Added} −{diff.Removed}");
        }) { Diff = diff };
    }
}
