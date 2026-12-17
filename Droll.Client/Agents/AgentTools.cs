using Droll.Client.Tools;
using System.Text.Json.Nodes;

namespace Droll.Client.Agents;

public abstract class AgentTool(AgentTeam team) : Tool
{
    protected const string WhatAgentsKnow = "The agent can read the project but not change it, and it does not know this conversation, so tell it everything that matters.";

    protected AgentTeam Team => team;
    protected abstract string RequestName { get; }
    protected abstract string RequestDescription { get; }

    public override bool IsAvailable => team.Available.Count > 0;

    public override JsonObject Parameters
    {
        get
        {
            var agents = team.Available;
            var schema = Schema($"agent {RequestName}",
                ("agent", "string", $"Who to ask: {string.Join(", ", agents.Select(a => a.Description))}"),
                (RequestName, "string", RequestDescription));
            schema["properties"]!["agent"]!["enum"] = new JsonArray([.. agents.Select(a => (JsonNode)a.Name)]);
            return schema;
        }
    }

    protected string TargetOf(ToolArguments a) => $"{a.Text("agent")}: {a.Text(RequestName)}";
}

public class AskExpertTool(AgentTeam team, ToolLimits limits) : AgentTool(team)
{
    public override string Name => "ask_expert";
    public override string Description => $"Asks an agent on another model and waits for its answer. Use it for a second opinion, a review or a hard question. {WhatAgentsKnow}";
    public override ToolKind Kind => ToolKind.Ask;
    protected override string RequestName => "question";
    protected override string RequestDescription => "The question, with the files and facts it is about";

    public override (string, string) Describe(ToolArguments a) => ("Ask", TargetOf(a));

    public override Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var agent = Team.Find(a.Required("agent"));
        var question = a.Required(RequestName);
        return Task.FromResult(new ToolPlan(async (output, cancel) =>
        {
            var steps = 0;
            var answer = await Team.RunAsync(agent, question, step =>
            {
                steps++;
                output(step + "\n");
            }, cancel);
            return new ToolResult(limits.Cut(answer), steps > 0 ? $"answered after {steps} step{(steps == 1 ? "" : "s")}" : "answered");
        }));
    }
}

public class StartTaskTool(AgentTeam team, BackgroundTasks tasks) : AgentTool(team)
{
    public override string Name => "start_background_task";
    public override string Description => $"Gives a task to an agent that works on it in the background while you go on. Its result is sent to you when it is ready. Use it for reviews and research that take a while. {WhatAgentsKnow}";
    public override ToolKind Kind => ToolKind.Read;
    protected override string RequestName => "task";
    protected override string RequestDescription => "What to find out, with the files and facts it is about and what the result should contain";

    public override (string, string) Describe(ToolArguments a) => ("Start task", TargetOf(a));

    public override Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var agent = Team.Find(a.Required("agent"));
        var request = a.Required(RequestName);
        return Task.FromResult(new ToolPlan((_, _) =>
        {
            var task = tasks.Start(agent, request);
            return Task.FromResult(new ToolResult($"Background task {task.Number} is running. Its result will be sent to you by itself, so do not wait for it and do not do the same work. Go on with something else, or end your answer.", $"task {task.Number}"));
        }));
    }
}
