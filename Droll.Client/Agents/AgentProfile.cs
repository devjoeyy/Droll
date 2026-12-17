using Droll.Client.Configuration;

namespace Droll.Client.Agents;

public record AgentProfile(string Name, SavedServer Server, ModelDto Model)
{
    public string Description => $"{Name} ({Format.Bytes(Model.SizeBytes)}, {Format.Count(Model.ContextLength)} tokens of context{(Model.Thinking ? ", thinks" : "")})";
}
