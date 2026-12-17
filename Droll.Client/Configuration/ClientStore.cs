using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Droll.Client.Configuration;

public record SavedServer(string Address, string Fingerprint, string Name)
{
    public string Email { get; init; } = "";
    public string Token { get; init; } = "";
    public Dictionary<string, bool> AgentChoices { get; init; } = [];

    [JsonIgnore]
    public bool IsSignedIn => Token.Length > 0;
    public bool IsSameAs(SavedServer other) => Address == other.Address || Fingerprint.Equals(other.Fingerprint, StringComparison.OrdinalIgnoreCase);
    public bool HasSameSessionAs(SavedServer other) => Address == other.Address && Token == other.Token;
    public SavedServer SignedOut() => this with { Token = "", Email = "" };
}

public record ClientSettings
{
    public SavedServer? Server { get; init; }
    public List<SavedServer> OtherServers { get; init; } = [];
    public string Model { get; init; } = "";
    public bool Thinking { get; init; } = true;

    [JsonIgnore]
    public IReadOnlyList<SavedServer> AllServers => Server == null ? OtherServers : [Server, .. OtherServers];

    public bool IsChatServer(SavedServer server) => Server != null && Server.IsSameAs(server);

    public ClientSettings WithServer(SavedServer server)
    {
        if (Server == null || IsChatServer(server)) return this with { Server = server, OtherServers = OthersWithout(server) };
        var isKnown = OtherServers.Any(server.IsSameAs);
        return this with { OtherServers = isKnown ? [.. OtherServers.Select(s => s.IsSameAs(server) ? server : s)] : [.. OtherServers, server] };
    }

    public ClientSettings WithChatServer(SavedServer server)
    {
        var others = OthersWithout(server);
        if (Server != null && !IsChatServer(server)) others.Insert(0, Server);
        return this with { Server = server, OtherServers = others };
    }

    public ClientSettings WithoutServer(SavedServer server) => this with { OtherServers = OthersWithout(server) };

    private List<SavedServer> OthersWithout(SavedServer server) => [.. OtherServers.Where(s => !s.IsSameAs(server))];

    public ClientSettings WithModel(ModelDto model) => this with { Model = model.Default ? "" : model.Id };

    public ModelDto? ModelFrom(IReadOnlyList<ModelDto> models) => models.FirstOrDefault(m => m.Id == Model) ?? models.FirstOrDefault(m => m.Default) ?? models.FirstOrDefault();

    public bool IsAgent(SavedServer server, string model) => server.AgentChoices.TryGetValue(model, out var chosen) ? chosen : !IsChatServer(server);
}

public class ClientStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;

    public ClientStore(string dataDirectory)
    {
        DataDirectory = dataDirectory;
        PrivateDirectory.Create(dataDirectory);
        _path = Path.Combine(dataDirectory, "client.json");
        try
        {
            if (File.Exists(_path)) Current = JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(_path), Options) ?? new();
        }
        catch (JsonException)
        {
        }
    }

    public static string DefaultDataDirectory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("DROLL_CLIENT_DATA");
            if (!string.IsNullOrEmpty(custom)) return Path.GetFullPath(custom);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Droll.Client");
        }
    }

    public string DataDirectory { get; }
    public ClientSettings Current { get; private set; } = new();

    public void Update(Func<ClientSettings, ClientSettings> change)
    {
        Current = change(Current);
        AtomicFile.Write(_path, JsonSerializer.Serialize(Current, Options));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    public static string Protect(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);
        if (OperatingSystem.IsWindows()) bytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public static string Unprotect(string token)
    {
        try
        {
            var bytes = Convert.FromBase64String(token);
            if (OperatingSystem.IsWindows() && bytes.Length > 0) bytes = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return "";
        }
    }
}
