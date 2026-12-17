using Droll.Server.Configuration;
using Droll.Server.Security;

namespace Droll.Tests;

public class SessionStoreTests
{
    private class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.Parse("2026-12-24T18:00:00Z");
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private readonly SettingsStore _settings = new(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N")));
    private SessionStore Open() => new(_settings, _clock);

    public SessionStoreTests() => _settings.Update(s => s with { AllowedEmails = ["owner@example.com"], SessionDays = 30 });

    [Fact]
    public void Sessions_survive_a_restart_without_storing_the_token()
    {
        var (token, _) = Open().Create("owner@example.com", "laptop");
        Assert.DoesNotContain(token, File.ReadAllText(Path.Combine(_settings.DataDirectory, "sessions.json")));
        Assert.Equal("laptop", Open().Validate(token)?.Device);
    }

    [Fact]
    public void Sessions_expire()
    {
        var store = Open();
        var (token, _) = store.Create("owner@example.com", "laptop");
        _clock.Now += TimeSpan.FromDays(29);
        Assert.NotNull(store.Validate(token));
        _clock.Now += TimeSpan.FromDays(2);
        Assert.Null(store.Validate(token));
    }

    [Fact]
    public void Revoking_and_removing_the_email_end_a_session()
    {
        var store = Open();
        var (first, session) = store.Create("owner@example.com", "laptop");
        var (second, _) = store.Create("owner@example.com", "desktop");
        Assert.True(store.Revoke(session.Id));
        Assert.Null(store.Validate(first));
        Assert.NotNull(store.Validate(second));
        _settings.Update(s => s with { AllowedEmails = [] });
        Assert.Null(store.Validate(second));
    }
}
