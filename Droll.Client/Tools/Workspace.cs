using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Droll.Client.Tools;

public partial class Workspace
{
    private static readonly string[] SkippedFolders = [".git", ".hg", ".svn", ".vs", ".idea", "node_modules", "bin", "obj", "dist", "target", "__pycache__", ".venv", "venv", ".next", "packages"];
    private const int MaxFiles = 50_000;
    public static readonly StringComparison PathComparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public Workspace(string root)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _realRoot = RealPath(Root);
    }

    private readonly string _realRoot;
    public string Root { get; }
    public string Name
    {
        get
        {
            var name = Path.GetFileName(Root);
            return name.Length > 0 ? name : Root;
        }
    }

    [GeneratedRegex("^/([a-zA-Z])(/|$)")]
    private static partial Regex BashDrive { get; }

    [GeneratedRegex(@"^git~\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex ShortGitName { get; }

    public string Resolve(string path, bool forWriting = false)
    {
        path = path.Trim();
        if (path.StartsWith('@')) path = path[1..];
        if (path.Length == 0) path = ".";
        if (path.Contains('\0')) throw new ToolException("The path is not valid.");
        if (OperatingSystem.IsWindows()) path = BashDrive.Replace(path, "$1:/");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, Root));
        if (!IsInside(full, Root) && !IsInside(full, _realRoot)) throw new ToolException($"'{path}' is outside the project folder. Only files inside {Root} can be used.");
        if (!IsInside(RealPath(full), _realRoot)) throw new ToolException($"'{path}' is a link that leads outside the project folder.");

        var relative = Relative(full);
        if (OperatingSystem.IsWindows() && relative.Contains(':')) throw new ToolException("The path is not valid.");
        if (forWriting && RealPath(full)[_realRoot.Length..].Split(Path.DirectorySeparatorChar).Concat(relative.Split('/'))
                .Any(part => part.Equals(".git", StringComparison.OrdinalIgnoreCase) || ShortGitName.IsMatch(part)))
            throw new ToolException("Files inside .git cannot be changed.");
        return full;
    }

    public string Relative(string full)
    {
        var relative = Path.GetRelativePath(IsInside(full, Root) ? Root : _realRoot, full);
        return relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    public async Task<List<string>> ListFilesAsync(CancellationToken token)
    {
        var files = await ListWithGitAsync(token) ?? await Task.Run(() => Walk(token), token);
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    private async Task<List<string>?> ListWithGitAsync(CancellationToken token)
    {
        var git = Programs.OnPath("git").FirstOrDefault();
        if (git == null) return null;
        try
        {
            var start = new ProcessStartInfo(git) { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = new System.Text.UTF8Encoding(false) };
            foreach (var argument in (string[])["-c", "core.fsmonitor=false", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--deduplicate"]) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            process.StandardInput.Close();
            _ = process.StandardError.ReadToEndAsync(token);
            var output = await process.StandardOutput.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            return process.ExitCode != 0 ? null : [.. output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Take(MaxFiles).Where(f => File.Exists(Path.Combine(Root, f)))];
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private List<string> Walk(CancellationToken token)
    {
        var files = new List<string>();
        var folders = new Queue<DirectoryInfo>([new DirectoryInfo(Root)]);
        while (folders.TryDequeue(out var folder) && files.Count < MaxFiles)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    if (entry is FileInfo) files.Add(Relative(entry.FullName));
                    else if (entry is DirectoryInfo child && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && !SkippedFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)) folders.Enqueue(child);
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
            }
        }
        return files;
    }

    private static bool IsInside(string path, string root) =>
        path.Equals(root, PathComparison) || path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, PathComparison);

    private static string RealPath(string full)
    {
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                var target = info.LinkTarget != null ? info.ResolveLinkTarget(returnFinalTarget: true) : null;
                if (target != null) current = Path.TrimEndingDirectorySeparator(target.FullName);
            }
            catch (IOException)
            {
                throw new ToolException($"The link '{part}' cannot be followed.");
            }
        }
        return current;
    }

    public static Func<string, bool> Glob(string glob)
    {
        glob = glob.Trim().Replace('\\', '/').TrimStart('/');
        if (glob.StartsWith("./")) glob = glob[2..];
        if (glob.Length == 0) return _ => true;
        var pattern = new System.Text.StringBuilder(glob.Contains('/') ? "^" : "(^|/)");
        for (var i = 0; i < glob.Length; i++)
        {
            if (glob[i..].StartsWith("**/")) { pattern.Append("(.*/)?"); i += 2; }
            else if (glob[i..].StartsWith("**")) { pattern.Append(".*"); i++; }
            else if (glob[i] == '*') pattern.Append("[^/]*");
            else if (glob[i] == '?') pattern.Append("[^/]");
            else if (glob[i] == '{' && glob.IndexOf('}', i) > 0)
            {
                var end = glob.IndexOf('}', i);
                pattern.Append('(').Append(string.Join('|', glob[(i + 1)..end].Split(',').Select(Regex.Escape))).Append(')');
                i = end;
            }
            else pattern.Append(Regex.Escape(glob[i].ToString()));
        }
        var regex = new Regex(pattern.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
        return regex.IsMatch;
    }
}
