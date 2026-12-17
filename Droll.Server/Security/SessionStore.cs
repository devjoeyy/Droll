using Droll.Server.Configuration;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Droll.Server.Security;

public record Session
{
    public string Id { get; init; } = "";
    public string TokenHash { get; init; } = "";
    public string Email { get; init; } = "";
    public string Device { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset LastSeenAt { get; init; }
}

public class SessionStore
{
    private static readonly TimeSpan LastSeenPrecision = TimeSpan.FromMinutes(1);
    private readonly object _lock = new();
    private readonly string _path;
    private readonly SettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, Session> _sessions;

    public SessionStore(SettingsStore settings, TimeProvider? time = null)
    {
        _settings = settings;
        _time = time ?? TimeProvider.System;
        _path = Path.Combine(settings.DataDirectory, "sessions.json");
        _sessions = Load().ToDictionary(s => s.TokenHash);
    }

    public List<Session> Snapshot()
    {
        lock (_lock) return [.. _sessions.Values.Where(IsValid).OrderByDescending(s => s.LastSeenAt)];
    }

    public (string Token, Session Session) Create(string email, string device)
    {
        var token = "droll_" + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = _time.GetUtcNow();
        var session = new Session
        {
            Id = Guid.NewGuid().ToString("N"),
            TokenHash = Hash(token),
            Email = email,
            Device = device,
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.AddDays(_settings.Current.SessionDays),
        };
        lock (_lock)
        {
            foreach (var expired in _sessions.Values.Where(s => !IsValid(s)).ToList()) _sessions.Remove(expired.TokenHash);
            _sessions[session.TokenHash] = session;
            Save();
        }
        return (token, session);
    }

    public Session? Validate(string token)
    {
        var hash = Hash(token);
        lock (_lock)
        {
            if (!_sessions.TryGetValue(hash, out var session) || !IsValid(session)) return null;
            var now = _time.GetUtcNow();
            if (now - session.LastSeenAt < LastSeenPrecision) return session;
            _sessions[hash] = session = session with { LastSeenAt = now };
            Save();
            return session;
        }
    }

    public bool Revoke(string id)
    {
        lock (_lock)
        {
            var session = _sessions.Values.FirstOrDefault(s => s.Id == id);
            if (session == null) return false;
            _sessions.Remove(session.TokenHash);
            Save();
            return true;
        }
    }

    private bool IsValid(Session session) => session.ExpiresAt > _time.GetUtcNow() && _settings.Current.IsAllowed(session.Email);

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private void Save() => AtomicFile.Write(_path, JsonSerializer.Serialize(_sessions.Values));

    private List<Session> Load()
    {
        if (!File.Exists(_path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<Session>>(File.ReadAllText(_path)) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
