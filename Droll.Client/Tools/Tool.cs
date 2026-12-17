using System.Text.Json;
using System.Text.Json.Nodes;

namespace Droll.Client.Tools;

public class ToolException(string message) : Exception(message);

public enum ToolKind { Read, Ask, Edit, Execute }

public record ToolPlan(Func<Action<string>, CancellationToken, Task<ToolResult>> Run)
{
    public Diff? Diff { get; init; }
}

public record ToolResult(string Text, string Summary, bool Failed = false);

public abstract class Tool
{
    public abstract string Name { get; }
    public abstract string Description { get; }
    public abstract JsonObject Parameters { get; }
    public abstract ToolKind Kind { get; }
    public virtual bool IsAvailable => true;
    public bool ChangesNothing => Kind is ToolKind.Read or ToolKind.Ask;
    public abstract (string Verb, string Target) Describe(ToolArguments arguments);
    public abstract Task<ToolPlan> PlanAsync(ToolArguments arguments, CancellationToken token);

    public ToolDto ToDto() => new("function", new JsonObject { ["name"] = Name, ["description"] = Description, ["parameters"] = Parameters.DeepClone() });

    protected static JsonObject Schema(string required, params (string Name, string Type, string Description)[] properties)
    {
        var all = new JsonObject();
        foreach (var (name, type, description) in properties) all[name] = new JsonObject { ["type"] = type, ["description"] = description };
        return new JsonObject { ["type"] = "object", ["properties"] = all, ["required"] = new JsonArray([.. required.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r => (JsonNode)r)]) };
    }
}

public class ToolArguments(JsonObject values)
{
    public static ToolArguments Parse(string json)
    {
        try
        {
            return new(JsonNode.Parse(json) as JsonObject ?? throw new ToolException("The arguments must be a JSON object."));
        }
        catch (JsonException)
        {
            throw new ToolException("The arguments are not valid JSON.");
        }
    }

    public string? Text(string name) => values[name] is JsonValue value ? value.TryGetValue<string>(out var text) ? text : value.ToJsonString() : null;
    public string Required(string name) => Text(name) ?? throw new ToolException($"The argument '{name}' is missing.");
    public bool Flag(string name) => values[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    public int Number(string name, int otherwise, int minimum, int maximum) =>
        values[name] is JsonValue value && value.TryGetValue<double>(out var number) ? (int)Math.Clamp(number, minimum, maximum) : otherwise;
}
