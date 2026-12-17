using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Droll.Client.Tools;

public class ToolLimits
{
    public int MaxChars { get; private set; } = 10_000;
    public void FitContext(int contextTokens) => MaxChars = Math.Clamp(contextTokens * 3 / 5, 5_000, 40_000);
    public string Cut(string text) => text.Length > MaxChars ? text[..MaxChars] + "\n... (cut off)" : text;
}

public class ListFilesTool(Workspace workspace, ToolLimits limits) : Tool
{
    public override string Name => "list_files";
    public override string Description => "Lists the files of the project, without the ones git ignores.";
    public override ToolKind Kind => ToolKind.Read;
    public override JsonObject Parameters { get; } = Schema("",
        ("path", "string", "Folder to list, the whole project if left out"),
        ("glob", "string", "Only files that match, like *.cs or src/**/*.ts"));

    public override (string, string) Describe(ToolArguments a)
    {
        var target = string.Join(' ', new[] { a.Text("path"), a.Text("glob") }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return ("List", target.Length > 0 ? target : "files");
    }

    public override Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var folder = workspace.Relative(workspace.Resolve(a.Text("path") ?? "."));
        var matches = Workspace.Glob(a.Text("glob") ?? "");
        return Task.FromResult(new ToolPlan(async (_, cancel) =>
        {
            var files = (await workspace.ListFilesAsync(cancel)).Where(f => folder == "." || f.StartsWith(folder + "/", Workspace.PathComparison)).Where(matches).ToList();
            if (files.Count == 0) return new ToolResult("No files found.", "nothing found");
            var text = new StringBuilder();
            var shown = 0;
            foreach (var file in files)
            {
                if (text.Length + file.Length > limits.MaxChars) break;
                text.Append(file).Append('\n');
                shown++;
            }
            if (shown == files.Count) return new ToolResult(text.ToString(), $"{files.Count} files");
            var folders = files.Skip(shown).GroupBy(f => f.Contains('/') ? f[..f.LastIndexOf('/')] : ".").OrderByDescending(g => g.Count()).Take(20);
            text.Append($"... and {files.Count - shown} more files, most of them in:\n").AppendJoin('\n', folders.Select(g => $"{g.Key}/ ({g.Count()})")).Append("\nUse path or glob to narrow it down.");
            return new ToolResult(text.ToString(), $"{files.Count} files");
        }));
    }
}

public class ReadFileTool(Workspace workspace, ToolLimits limits) : Tool
{
    private const int DefaultLines = 400;

    public override string Name => "read_file";
    public override string Description => "Reads a text file. Every line starts with its number and a |, which are not part of the file.";
    public override ToolKind Kind => ToolKind.Read;
    public override JsonObject Parameters { get; } = Schema("path",
        ("path", "string", "File to read"),
        ("start_line", "integer", "First line to read, 1 if left out"),
        ("line_count", "integer", $"How many lines to read, {DefaultLines} if left out"));

    public override (string, string) Describe(ToolArguments a)
    {
        var path = a.Text("path") ?? "";
        var start = a.Number("start_line", 1, 1, int.MaxValue);
        return ("Read", start > 1 ? $"{path} from line {start}" : path);
    }

    public override Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var path = workspace.Resolve(a.Required("path"));
        var shown = workspace.Relative(path);
        return Task.FromResult(new ToolPlan(async (_, cancel) =>
        {
            var file = await FileText.ReadAsync(path, shown, cancel);
            if (file.Text.Length == 0) return new ToolResult("The file is empty.", "empty");
            var lines = (file.Text.EndsWith('\n') ? file.Text[..^1] : file.Text).Split('\n');
            var start = a.Number("start_line", 1, 1, int.MaxValue);
            if (start > lines.Length) throw new ToolException($"The file only has {lines.Length} lines.");
            var count = a.Number("line_count", DefaultLines, 1, 100_000);
            var text = new StringBuilder();
            var next = start;
            while (next <= lines.Length && next < (long)start + count)
            {
                var line = $"{next}|{lines[next - 1].TrimEnd('\r')}";
                if (line.Length > limits.MaxChars / 2) line = line[..(limits.MaxChars / 2)] + "... (the line is longer)";
                if (text.Length + line.Length > limits.MaxChars) break;
                text.Append(line).Append('\n');
                next++;
            }
            if (next <= lines.Length) text.Append($"... the file has {lines.Length} lines, continue with start_line {next}");
            return new ToolResult(text.ToString(), next - start == lines.Length ? $"{lines.Length} lines" : $"lines {start}-{next - 1} of {lines.Length}");
        }));
    }
}

public class SearchTool(Workspace workspace, ToolLimits limits) : Tool
{
    private const int MaxMatches = 150;
    private const int MaxLine = 240;
    private const int MaxFileBytes = 2 * 1024 * 1024;

    public override string Name => "search";
    public override string Description => "Searches the content of the project's files with a regular expression. Returns path:line: text.";
    public override ToolKind Kind => ToolKind.Read;
    public override JsonObject Parameters { get; } = Schema("pattern",
        ("pattern", "string", "Regular expression, upper and lower case are the same"),
        ("glob", "string", "Only files that match, like *.cs or src/**"));

    public override (string, string) Describe(ToolArguments a) => ("Search", $"\"{a.Text("pattern")}\"" + (string.IsNullOrWhiteSpace(a.Text("glob")) ? "" : $" in {a.Text("glob")}"));

    public override Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var pattern = a.Required("pattern");
        if (pattern.Length == 0) throw new ToolException("The pattern is empty.");
        Regex regex;
        try
        {
            regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException)
        {
            regex = new Regex(Regex.Escape(pattern), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        var glob = Workspace.Glob(a.Text("glob") ?? "");
        return Task.FromResult(new ToolPlan((_, cancel) => Task.Run(() => SearchAsync(regex, glob, cancel), cancel)));
    }

    private async Task<ToolResult> SearchAsync(Regex regex, Func<string, bool> glob, CancellationToken token)
    {
        var text = new StringBuilder();
        var (matches, files) = (0, 0);
        var full = false;
        foreach (var file in (await workspace.ListFilesAsync(token)).Where(glob))
        {
            token.ThrowIfCancellationRequested();
            FileText? content;
            try
            {
                var path = workspace.Resolve(file);
                if (new FileInfo(path).Length > MaxFileBytes) continue;
                content = FileText.Decode(await File.ReadAllBytesAsync(path, token));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ToolException)
            {
                continue;
            }
            if (content == null) continue;
            var before = matches;
            var lines = content.Text.Split('\n');
            for (var i = 0; i < lines.Length && !full; i++)
            {
                try
                {
                    if (!regex.IsMatch(lines[i])) continue;
                }
                catch (RegexMatchTimeoutException)
                {
                    throw new ToolException("The pattern takes too long, use a simpler one.");
                }
                var line = lines[i].Trim();
                text.Append($"{file}:{i + 1}: {(line.Length > MaxLine ? line[..MaxLine] + "..." : line)}\n");
                full = ++matches >= MaxMatches || text.Length > limits.MaxChars;
            }
            if (matches > before) files++;
            if (full) break;
        }
        if (matches == 0) return new ToolResult("No matches.", "no matches");
        if (full) text.Append("... there are more matches, use a more specific pattern or glob");
        return new ToolResult(text.ToString(), $"{matches}{(full ? "+" : "")} matches in {files} file{(files == 1 ? "" : "s")}");
    }
}
