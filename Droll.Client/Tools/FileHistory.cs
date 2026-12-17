namespace Droll.Client.Tools;

public class FileHistory
{
    private record Change(byte[]? Before, byte[] After);
    private static readonly StringComparer PathComparer = StringComparer.FromComparison(Workspace.PathComparison);
    private readonly Stack<Dictionary<string, Change>> _requests = [];

    public void BeginRequest()
    {
        if (_requests.Count == 0 || _requests.Peek().Count > 0) _requests.Push(new(PathComparer));
    }

    public int ChangedFiles => _requests.Count > 0 ? _requests.Peek().Count : 0;

    public async Task WriteAsync(string path, byte[] content, CancellationToken token)
    {
        var before = File.Exists(path) ? await File.ReadAllBytesAsync(path, token) : null;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, CancellationToken.None);
        if (_requests.Count == 0) _requests.Push(new(PathComparer));
        var changes = _requests.Peek();
        changes[path] = new Change(changes.TryGetValue(path, out var earlier) ? earlier.Before : before, content);
    }

    public (List<string> Restored, List<string> Skipped) Undo()
    {
        while (_requests.Count > 0 && _requests.Peek().Count == 0) _requests.Pop();
        var (restored, skipped) = (new List<string>(), new List<string>());
        if (_requests.Count == 0) return (restored, skipped);
        foreach (var (path, change) in _requests.Pop())
        {
            var current = File.Exists(path) ? File.ReadAllBytes(path) : null;
            if (current == null || !current.AsSpan().SequenceEqual(change.After))
            {
                skipped.Add(path);
                continue;
            }
            if (change.Before == null) File.Delete(path);
            else File.WriteAllBytes(path, change.Before);
            restored.Add(path);
        }
        return (restored, skipped);
    }
}
