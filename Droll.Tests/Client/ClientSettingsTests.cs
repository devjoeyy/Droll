using Droll.Client.Configuration;

namespace Droll.Tests.Client;

public class ClientSettingsTests
{
    private static readonly SavedServer Chat = new("https://chat:5443/", "AA", "CHAT") { Token = "t" };
    private static readonly SavedServer Other = new("https://other:5443/", "BB", "OTHER") { Token = "t" };

    private static ModelDto Model(string id, bool isDefault) => new(id, "model", "droll", isDefault, false, 8000, true, "", "", 0);
    private static IEnumerable<string> Names(ClientSettings settings) => settings.AllServers.Select(s => s.Name);

    [Fact]
    public void The_first_server_is_for_the_chat()
    {
        var settings = new ClientSettings().WithServer(Chat).WithServer(Other);
        Assert.True(settings.IsChatServer(Chat));
        Assert.Equal(["CHAT", "OTHER"], Names(settings));
        Assert.Equal(["CHAT"], Names(settings.WithoutServer(Other)));
    }

    [Fact]
    public void Another_server_can_take_over_the_chat()
    {
        var settings = new ClientSettings().WithServer(Chat).WithServer(Other).WithChatServer(Other);
        Assert.True(settings.IsChatServer(Other));
        Assert.Equal(["OTHER", "CHAT"], Names(settings));
        Assert.Equal(["OTHER", "CHAT"], Names(settings.WithChatServer(Other)));
    }

    [Fact]
    public void Signing_in_again_or_choosing_agents()
    {
        Assert.True(Chat.HasSameSessionAs(Chat with { AgentChoices = new() { ["m"] = true } }));
        Assert.False(Chat.HasSameSessionAs(Chat with { Token = "new" }));
        Assert.False(Chat.HasSameSessionAs(Other));
    }

    [Fact]
    public void The_chosen_model_or_the_default_of_the_server()
    {
        var small = Model("small", isDefault: false);
        var large = Model("large", isDefault: true);
        var settings = new ClientSettings();
        Assert.Null(settings.ModelFrom([]));
        Assert.Equal(large, settings.ModelFrom([small, large]));
        Assert.Equal(small, settings.WithModel(small).ModelFrom([small, large]));
        Assert.Equal(large, settings.WithModel(small).ModelFrom([large]));
        Assert.Equal("", settings.WithModel(large).Model);
    }

    [Fact]
    public void The_same_server_is_not_saved_twice()
    {
        var settings = new ClientSettings().WithServer(Chat).WithServer(Other);
        settings = settings.WithServer(Other with { Address = "https://192.168.1.20:5443/", Name = "BY IP" });
        Assert.Equal(["CHAT", "BY IP"], Names(settings));
        settings = settings.WithServer(Chat with { Fingerprint = "CC", Name = "INSTALLED AGAIN" });
        Assert.Equal(["INSTALLED AGAIN", "BY IP"], Names(settings));
        Assert.True(settings.IsChatServer(Chat));
    }

    [Fact]
    public void Models_of_other_servers_help_unless_told_otherwise()
    {
        var settings = new ClientSettings().WithServer(Chat).WithServer(Other);
        Assert.False(settings.IsAgent(Chat, "m"));
        Assert.True(settings.IsAgent(Other, "m"));
        Assert.True(settings.IsAgent(Chat with { AgentChoices = new() { ["m"] = true } }, "m"));
        Assert.False(settings.IsAgent(Other with { AgentChoices = new() { ["m"] = false } }, "m"));
    }

    [Fact]
    public void Settings_survive_a_restart_and_old_ones_can_be_read()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(folder, "client.json"), """{"Server": {"Address": "https://chat:5443/", "Fingerprint": "AA", "Name": "CHAT", "Email": "", "Token": "t"}, "Model": "m", "Thinking": false}""");
        var store = new ClientStore(folder);
        Assert.True(store.Current.IsChatServer(Chat));
        store.Update(s => s.WithServer(Other with { AgentChoices = new() { ["m"] = false } }));

        var again = new ClientStore(folder).Current;
        Assert.Equal(["CHAT", "OTHER"], Names(again));
        Assert.False(again.IsAgent(again.OtherServers[0], "m"));
        Assert.False(again.Thinking);
    }
}
