using System.Text;

namespace Droll.Server.Inference;

public record PromptPart(string Text, bool Markup);

public static class PromptBuilder
{
    public const string ToolCallStart = "<tool_call>";
    public const string ToolCallEnd = "</tool_call>";
    public const string ThinkStart = "<think>";
    public const string ThinkEnd = "</think>";

    private const char PlaceholderStart = '\uE000';
    private const char PlaceholderEnd = '\uE001';

    public delegate string Template(IReadOnlyList<(string Role, string Content)> messages);

    public static List<PromptPart> Build(ChatRequest request, bool canThink, Template template)
    {
        var contents = new List<(string Role, string Content)>();
        AddSystem(contents, request);
        foreach (var message in request.Messages.SkipWhile(IsSystem))
        {
            if (message.Role == "tool")
            {
                var response = $"<tool_response>\n{message.Content}\n</tool_response>";
                if (contents is [.., ("tool", var previous)]) contents[^1] = ("tool", $"{previous}\n{response}");
                else contents.Add(("tool", response));
            }
            else contents.Add((message.Role, message.Role == "assistant" ? WriteAnswer(message, canThink) : message.Content));
        }

        var text = template([.. contents.Select((c, i) => (c.Role == "tool" ? "user" : c.Role, $"{PlaceholderStart}{i}{PlaceholderEnd}"))]);
        var parts = new List<PromptPart>();
        var position = 0;
        while (true)
        {
            var start = text.IndexOf(PlaceholderStart, position);
            if (start < 0) break;
            var end = text.IndexOf(PlaceholderEnd, start);
            parts.Add(new(text[position..start], true));
            parts.Add(new(contents[int.Parse(text.AsSpan(start + 1, end - start - 1))].Content, false));
            position = end + 1;
        }
        var opening = text[position..];
        if (canThink) opening += request.Thinking ? $"{ThinkStart}\n" : $"{ThinkStart}\n\n{ThinkEnd}\n\n";
        if (request.ToolChoice == ToolChoice.Required) opening += $"{ToolCallStart}\n";
        parts.Add(new(opening, true));
        return [.. parts.Where(p => p.Text.Length > 0)];
    }

    private static bool IsSystem(ChatMessage message) => message.Role == "system";

    private static void AddSystem(List<(string, string)> contents, ChatRequest request)
    {
        var system = string.Join("\n\n", request.Messages.TakeWhile(IsSystem).Select(m => m.Content));
        if (request.Tools.Count > 0 && request.ToolChoice != ToolChoice.None)
        {
            var tools = new StringBuilder("# Tools\n\nYou may call one or more functions to assist with the user query.\n\n");
            tools.Append("You are provided with function signatures within <tools></tools> XML tags:\n<tools>");
            foreach (var tool in request.Tools) tools.Append('\n').Append(tool.Json);
            tools.Append("\n</tools>\n\nFor each function call, return a json object with function name and arguments within <tool_call></tool_call> XML tags:\n");
            tools.Append("<tool_call>\n{\"name\": <function-name>, \"arguments\": <args-json-object>}\n</tool_call>");
            system = system.Length > 0 ? $"{system}\n\n{tools}" : tools.ToString();
        }
        if (system.Length > 0) contents.Add(("system", system));
    }

    private static string WriteAnswer(ChatMessage message, bool canThink)
    {
        var text = new StringBuilder();
        if (canThink) text.Append($"{ThinkStart}\n{message.Reasoning}\n{ThinkEnd}\n\n");
        text.Append(message.Content);
        var first = true;
        foreach (var call in message.ToolCalls ?? [])
        {
            if (!first || (message.Content.Length > 0 && !char.IsWhiteSpace(message.Content[^1]))) text.Append('\n');
            text.Append($"{ToolCallStart}\n{{\"name\": {JsonSchemaGrammar.Quote(call.Name)}, \"arguments\": {call.Arguments}}}\n{ToolCallEnd}");
            first = false;
        }
        return text.ToString();
    }
}
