using System.Text.Json;
using System.Text.Json.Serialization;

namespace Droll.Server.Configuration;

public class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IgnoreReadOnlyProperties = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private readonly object _lock = new();
    private readonly string _path;
    private volatile ServerSettings _current;

    public SettingsStore(string dataDirectory)
    {
        DataDirectory = dataDirectory;
        PrivateDirectory.Create(dataDirectory);
        _path = Path.Combine(dataDirectory, "settings.json");
        _current = File.Exists(_path) ? Load() : new ServerSettings();
    }

    public static string DefaultDataDirectory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("DROLL_DATA");
            if (!string.IsNullOrEmpty(custom)) return Path.GetFullPath(custom);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Droll");
        }
    }

    public string DataDirectory { get; }
    public ServerSettings Current => _current;
    public string ModelsDirectory => _current.ModelsDirectory.Length > 0 ? _current.ModelsDirectory : Path.Combine(DataDirectory, "models");

    public ServerSettings Update(Func<ServerSettings, ServerSettings> change)
    {
        lock (_lock)
        {
            var next = change(_current);
            AtomicFile.Write(_path, JsonSerializer.Serialize(next, JsonOptions));
            return _current = next;
        }
    }

    public void UpdateModel(string modelId, Func<ModelOptions, ModelOptions> change) =>
        Update(s => s with { Models = new(s.Models) { [modelId] = change(s.OptionsFor(modelId)) } });

    private ServerSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<ServerSettings>(File.ReadAllText(_path), JsonOptions) ?? new ServerSettings();
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"{_path} is not valid JSON ({e.Message}). Fix or delete it.", e);
        }
    }
}
