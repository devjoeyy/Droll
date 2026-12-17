using Droll.Client.Agents;
using Droll.Client.Configuration;
using System.Collections.Concurrent;

namespace Droll.Client.Connection;

public enum ConnectionState { Unknown, Ready, SignedOut, Failed }

public record ServerConnection(SavedServer Server, ConnectionState State)
{
    public IReadOnlyList<ModelDto> Models { get; init; } = [];
    public string Problem { get; init; } = "";
}

public class ServerConnections(ClientStore store)
{
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(5);
    private readonly ConcurrentDictionary<string, ServerConnection> _lastChecks = [];

    public IReadOnlyList<ServerConnection> All => [.. store.Current.AllServers.Select(ConnectionOf)];

    public IReadOnlyList<AgentProfile> Agents
    {
        get
        {
            var settings = store.Current;
            var ready = All.Where(c => c.State == ConnectionState.Ready);
            return [.. ready.SelectMany(c => c.Models.Where(m => settings.IsAgent(c.Server, m.Id)).Select(m => new AgentProfile($"{m.Id}@{UniqueName(c.Server)}", c.Server, m)))];
        }
    }

    public async Task CheckAllAsync() => await Task.WhenAll(store.Current.AllServers.Select(CheckAsync));

    private ServerConnection ConnectionOf(SavedServer server)
    {
        if (!server.IsSignedIn) return new ServerConnection(server, ConnectionState.SignedOut);
        return _lastChecks.TryGetValue(server.Address, out var check) ? check with { Server = server } : new ServerConnection(server, ConnectionState.Unknown);
    }

    private string UniqueName(SavedServer server)
    {
        var isUnique = store.Current.AllServers.Count(s => s.Name == server.Name) == 1;
        return isUnique ? server.Name : new Uri(server.Address).Authority;
    }

    private async Task CheckAsync(SavedServer server)
    {
        if (server.IsSignedIn) _lastChecks[server.Address] = await AskForModelsAsync(server);
    }

    private static async Task<ServerConnection> AskForModelsAsync(SavedServer server)
    {
        using var client = ServerClient.For(server);
        using var limit = new CancellationTokenSource(LongestCheck);
        try
        {
            return new ServerConnection(server, ConnectionState.Ready) { Models = await client.GetModelsAsync(limit.Token) };
        }
        catch (SessionEndedException)
        {
            return new ServerConnection(server, ConnectionState.SignedOut);
        }
        catch (OperationCanceledException)
        {
            return new ServerConnection(server, ConnectionState.Failed) { Problem = $"Nothing answers at {client.Address.Authority}. Is the Droll server running?" };
        }
        catch (Exception e)
        {
            return new ServerConnection(server, ConnectionState.Failed) { Problem = e.Message };
        }
    }
}
