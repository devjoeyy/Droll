using Droll.Server.Configuration;
using Droll.Server.Inference;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Droll.Server.Api;

public static class ChatRequestParser
{
    private static readonly string[] Roles = ["system", "user", "assistant", "tool"];

    public static ChatRequest Parse(CompletionRequest dto, ModelOptions options)
    {
        if (dto.Messages == null || dto.Messages.Count == 0) throw Invalid("messages must not be empty.");
        var tools = dto.Tools?.Select(ParseTool).ToList() ?? [];
        var (choice, onlyTool) = ParseToolChoice(dto.ToolChoice);
        if (onlyTool != null)
        {
            tools = [.. tools.Where(t => t.Name == onlyTool)];
            if (tools.Count == 0) throw Invalid($"tool_choice names '{onlyTool}', which is not one of the tools.");
        }
        if (choice == ToolChoice.Required && tools.Count == 0) throw Invalid("tool_choice needs tools to choose from.");

        var grammar = ParseResponseFormat(dto.ResponseFormat);
        if (grammar != null && tools.Count > 0 && choice != ToolChoice.None) throw Invalid("response_format cannot be combined with tools.");

        var maxTokens = dto.MaxCompletionTokens ?? dto.MaxTokens ?? options.MaxOutputTokens;
        if (maxTokens < 1) throw Invalid("max_tokens must be at least 1.");

        var wantsThinking = dto.ReasoningEffort != null ? dto.ReasoningEffort != "none" : options.Thinking;
        var usesGrammar = grammar != null || choice == ToolChoice.Required;

        return new ChatRequest
        {
            Messages = [.. dto.Messages.Select(ParseMessage)],
            Tools = tools,
            ToolChoice = choice,
            ParallelToolCalls = dto.ParallelToolCalls ?? true,
            Grammar = grammar,
            Thinking = wantsThinking && !usesGrammar,
            Temperature = InRange(dto.Temperature ?? options.Temperature, 0, 2, "temperature"),
            TopP = InRange(dto.TopP ?? options.TopP, 0, 1, "top_p"),
            TopK = Math.Max(0, dto.TopK ?? options.TopK),
            Seed = dto.Seed,
            MaxTokens = maxTokens,
            Stop = ParseStop(dto.Stop),
        };
    }

    private static ChatMessage ParseMessage(MessageDto message)
    {
        var role = message.Role == "developer" ? "system" : message.Role;
        if (role == null || !Roles.Contains(role)) throw Invalid($"'{message.Role}' is not a role.");
        var calls = message.ToolCalls?.Select(ParseToolCall).ToList();
        return new ChatMessage(role, ParseContent(message.Content), message.ReasoningContent ?? "", calls);
    }

    private static ToolCall ParseToolCall(ToolCallDto call)
    {
        var name = call.Function?.Name;
        if (string.IsNullOrEmpty(name)) throw Invalid("A tool call has no name.");
        var arguments = string.IsNullOrWhiteSpace(call.Function!.Arguments) ? "{}" : call.Function.Arguments;
        try
        {
            using var _ = JsonDocument.Parse(arguments);
        }
        catch (JsonException)
        {
            throw Invalid($"The arguments of the call to '{name}' are not JSON.");
        }
        return new ToolCall(call.Id ?? "", name, arguments);
    }

    private static string ParseContent(JsonElement? content)
    {
        if (content == null || content.Value.ValueKind == JsonValueKind.Null) return "";
        var value = content.Value;
        if (value.ValueKind == JsonValueKind.String) return value.GetString()!;
        if (value.ValueKind != JsonValueKind.Array) throw Invalid("content must be text or a list of parts.");
        return string.Concat(value.EnumerateArray().Select(part =>
            TextOf(PropertyOf(part, "text")) ?? throw Invalid("Only text content is supported.")));
    }

    private static ToolDefinition ParseTool(ToolDto tool)
    {
        string? name = null;
        if (tool.Function?["name"] is JsonValue value) value.TryGetValue(out name);
        if (tool.Function == null || string.IsNullOrEmpty(name) || tool.Type is not (null or "function"))
            throw Invalid("Every tool needs the type 'function' and a name.");
        var json = new JsonObject { ["type"] = "function", ["function"] = tool.Function.DeepClone() };
        return new ToolDefinition(name, tool.Function["parameters"], json.ToJsonString(Json.Options));
    }

    private static (ToolChoice Choice, string? Name) ParseToolChoice(JsonElement? element)
    {
        if (element == null) return (ToolChoice.Auto, null);
        var choice = element.Value;
        if (choice.ValueKind == JsonValueKind.String)
        {
            return choice.GetString() switch
            {
                "auto" => (ToolChoice.Auto, null),
                "none" => (ToolChoice.None, null),
                "required" => (ToolChoice.Required, null),
                _ => throw Invalid("tool_choice must be auto, none, required or a function.")
            };
        }
        var name = TextOf(PropertyOf(PropertyOf(choice, "function"), "name"));
        if (name != null) return (ToolChoice.Required, name);
        throw Invalid("tool_choice must be auto, none, required or a function.");
    }

    private static JsonElement? PropertyOf(JsonElement? element, string name) =>
        element?.ValueKind == JsonValueKind.Object && element.Value.TryGetProperty(name, out var value) ? value : null;
    private static string? TextOf(JsonElement? element) =>
        element?.ValueKind == JsonValueKind.String ? element.Value.GetString() : null;

    private static string? ParseResponseFormat(ResponseFormatDto? format)
    {
        try
        {
            return format?.Type switch
            {
                null or "text" => null,
                "json_object" => JsonSchemaGrammar.ForAnyObject(),
                "json_schema" => JsonSchemaGrammar.ForSchema(format.JsonSchema?.Schema ?? throw Invalid("response_format has no schema.")),
                _ => throw Invalid($"'{format.Type}' is not a response format.")
            };
        }
        catch (SchemaException e)
        {
            throw new ChatRequestException("invalid_schema", e.Message);
        }
    }

    private static List<string> ParseStop(JsonElement? stop)
    {
        if (stop == null || stop.Value.ValueKind == JsonValueKind.Null) return [];
        var value = stop.Value;
        if (value.ValueKind == JsonValueKind.String)
        {
            var single = value.GetString()!;
            return single.Length > 0 ? [single] : [];
        }
        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(s => s.ValueKind != JsonValueKind.String)) throw Invalid("stop must be text or a list of texts.");
        return [.. value.EnumerateArray().Select(s => s.GetString()!).Where(s => s.Length > 0)];
    }

    private static float InRange(float value, float minimum, float maximum, string name) =>
        value >= minimum && value <= maximum ? value : throw Invalid($"{name} must be between {minimum} and {maximum}.");

    private static ChatRequestException Invalid(string message) => new("invalid_request", message);
}
