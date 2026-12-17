using Droll.Client.Connection;
using Droll.Client.Tools;
using System.Runtime.CompilerServices;

namespace Droll.Client.Agents;

public delegate IAsyncEnumerable<StreamEvent> AgentChat(AgentProfile agent, CompletionRequest request, CancellationToken token);

public class AgentTeam(Func<IReadOnlyList<AgentProfile>> available, AgentChat chat, Workspace workspace)
{
    public IReadOnlyList<AgentProfile> Available => available();

    public AgentProfile Find(string name) => Available.FirstOrDefault(a => a.Name == name)
        ?? throw new ToolException($"There is no agent called '{name}' right now. Available: {string.Join(", ", Available.Select(a => a.Name).DefaultIfEmpty("none"))}");

    public async Task<string> RunAsync(AgentProfile profile, string request, Action<string> onStep, CancellationToken token)
    {
        var limits = new ToolLimits();
        limits.FitContext(profile.Model.ContextLength);
        Tool[] tools = [new ListFilesTool(workspace, limits), new SearchTool(workspace, limits), new ReadFileTool(workspace, limits)];
        var agent = new Agent((completion, cancel) => chat(profile, completion, cancel), tools, new FileHistory(), new AgentSteps(onStep))
        {
            Conversation = new Conversation { Workspace = workspace.Root, System = SystemPrompt.BuildForExpert(workspace) },
            Model = profile.Model,
        };
        try
        {
            await agent.RunAsync(request, token);
        }
        catch (Exception e) when (e is ServerUnreachableException or SessionEndedException or ServerException or CertificateChangedException)
        {
            throw new ToolException($"{profile.Name} could not answer. {e.Message}");
        }
        return agent.FinalAnswer ?? throw new ToolException($"{profile.Name} stopped without an answer. Ask for less at once, or ask another agent.");
    }

    public static async IAsyncEnumerable<StreamEvent> ChatOverNetwork(AgentProfile agent, CompletionRequest request, [EnumeratorCancellation] CancellationToken token)
    {
        using var client = ServerClient.For(agent.Server);
        await foreach (var e in client.ChatAsync(request, token)) yield return e;
    }
}

public class AgentSteps(Action<string> onStep) : IAgentView
{
    public void ToolStarted(string id, string verb, string target, ToolKind kind, Diff? diff) => onStep($"{verb} {target}");
    public void Notice(string text) => onStep(text);
    public Task<Decision> AskAsync(string id, ToolKind kind, string target, CancellationToken token) => Task.FromResult(Decision.Deny);
    public void PromptRead(int done, int total) { }
    public void Reasoning(string text) { }
    public void Content(string text) { }
    public void ToolWriting(string name, int characters) { }
    public void ToolOutput(string id, string text) { }
    public void ToolFinished(string id, ToolResult result) { }
    public void AnswerFinished(UsageDto? usage) { }
    public void TaskResult(string text) { }
}
