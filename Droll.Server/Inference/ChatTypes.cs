using System.Text.Json.Nodes;

namespace Droll.Server.Inference;

public record ToolDefinition(string Name, JsonNode? Parameters, string Json);
public record ToolCall(string Id, string Name, string Arguments);
public record ChatMessage(string Role, string Content, string Reasoning = "", IReadOnlyList<ToolCall>? ToolCalls = null);

public enum ToolChoice { Auto, None, Required }

public record ChatRequest
{
    public required IReadOnlyList<ChatMessage> Messages { get; init; }
    public IReadOnlyList<ToolDefinition> Tools { get; init; } = [];
    public ToolChoice ToolChoice { get; init; }
    public bool ParallelToolCalls { get; init; } = true;
    public string? Grammar { get; init; }
    public bool Thinking { get; init; }
    public float Temperature { get; init; }
    public float TopP { get; init; }
    public int TopK { get; init; }
    public uint? Seed { get; init; }
    public int MaxTokens { get; init; }
    public IReadOnlyList<string> Stop { get; init; } = [];
}

public abstract record GenerationEvent;
public record PromptProgress(int Done, int Total) : GenerationEvent;
public record ReasoningDelta(string Text) : GenerationEvent;
public record ContentDelta(string Text) : GenerationEvent;
public record ToolCallStarted(int Index, string Id, string Name) : GenerationEvent;
public record ToolArgumentsDelta(int Index, string Text) : GenerationEvent;
public record Finished(string Reason, Usage Usage, bool Looped = false) : GenerationEvent;

public record Usage(int PromptTokens, int CachedTokens, int CompletionTokens, TimeSpan PromptTime, TimeSpan GenerationTime, int ContextSize)
{
    public double TokensPerSecond => GenerationTime > TimeSpan.Zero ? CompletionTokens / GenerationTime.TotalSeconds : 0;
}

public class ChatRequestException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
