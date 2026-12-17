using System.Text.RegularExpressions;

namespace Droll.Server.Inference;

public static partial class ToolCallOpening
{
    public static readonly string[] Tags = [PromptBuilder.ToolCallStart, "<function=", "<tools>", "<function_call>"];

    public static Match Find(string text) => Opening().Match(text);

    public static int LengthWaitingForJson(string text) => TagWaitingForJson().Match(text).Length;

    [GeneratedRegex(@"<tool_call>|<function=|<(tools|function_call)>\s*(?=\{)")]
    private static partial Regex Opening();

    [GeneratedRegex(@"<(tools|function_call)>\s*\z")]
    private static partial Regex TagWaitingForJson();
}
