using Droll.Server.Configuration;
using System.Text.RegularExpressions;

namespace Droll.Server.Models;

public partial class ModelLibrary(SettingsStore settings, ServerLog log)
{
    private readonly object _lock = new();
    private readonly Dictionary<string, (DateTime Modified, long Size, ModelInfo? Info)> _cache = [];
    private volatile IReadOnlyList<ModelInfo> _models = [];

    public IReadOnlyList<ModelInfo> Models => _models;

    public ModelInfo? Find(string id) => _models.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public ModelInfo? Default => Find(settings.Current.DefaultModel) ?? _models.FirstOrDefault();

    public void Refresh()
    {
        lock (_lock)
        {
            var directory = Directory.CreateDirectory(settings.ModelsDirectory).FullName;
            var models = new List<ModelInfo>();
            foreach (var path in Directory.EnumerateFiles(directory, "*.gguf", SearchOption.AllDirectories).Order())
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (IsCompanion(Path.GetRelativePath(directory, path))) continue;
                var files = new[] { path };
                var split = SplitName().Match(name);
                if (split.Success)
                {
                    if (int.Parse(split.Groups[2].Value) != 1) continue;
                    var total = int.Parse(split.Groups[3].Value);
                    name = split.Groups[1].Value;
                    files = [.. Enumerable.Range(1, total).Select(i => Path.Combine(Path.GetDirectoryName(path)!, $"{name}-{i:00000}-of-{total:00000}.gguf"))];
                    if (!files.All(File.Exists)) continue;
                }
                if (models.Any(m => m.Id.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    name = Path.GetRelativePath(directory, Path.Combine(Path.GetDirectoryName(path)!, name)).Replace('\\', '/');
                var info = Read(name, files);
                if (info != null) models.Add(info);
            }
            _models = models;
        }
    }

    public void Delete(ModelInfo model)
    {
        foreach (var file in model.Files) File.Delete(file);
        log.Info("models", $"Deleted {model.Id}");
        Refresh();
    }

    public static bool IsCompanion(string path) => Companion().IsMatch(path);

    private ModelInfo? Read(string id, string[] files)
    {
        var file = new FileInfo(files[0]);
        if (_cache.TryGetValue(files[0], out var cached) && cached.Modified == file.LastWriteTimeUtc && cached.Size == file.Length)
            return cached.Info == null ? null : cached.Info with { Id = id };
        ModelInfo? info = null;
        try
        {
            info = ModelInfo.Read(id, files);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            log.Warn("models", $"Skipped {file.Name}: {e.Message}");
        }
        _cache[files[0]] = (file.LastWriteTimeUtc, file.Length, info);
        return info;
    }

    [GeneratedRegex(@"^(.+)-(\d{5})-of-(\d{5})$")]
    public static partial Regex SplitName();
    [GeneratedRegex(@"(^|[\\/])(mmproj|mtp|imatrix|draft)[-_.\\/]|[-_.](mmproj|imatrix)[-_.]", RegexOptions.IgnoreCase)]
    private static partial Regex Companion();
}
