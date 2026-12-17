using System.Text.Json;
using System.Text.Json.Nodes;

namespace Droll.Shared.Api;

public record CompletionRequest
{
    public string? Model { get; init; }
    public List<MessageDto>? Messages { get; init; }
    public List<ToolDto>? Tools { get; init; }
    public JsonElement? ToolChoice { get; init; }
    public bool? ParallelToolCalls { get; init; }
    public ResponseFormatDto? ResponseFormat { get; init; }
    public bool Stream { get; init; }
    public StreamOptionsDto? StreamOptions { get; init; }
    public float? Temperature { get; init; }
    public float? TopP { get; init; }
    public int? TopK { get; init; }
    public uint? Seed { get; init; }
    public int? MaxTokens { get; init; }
    public int? MaxCompletionTokens { get; init; }
    public JsonElement? Stop { get; init; }
    public string? ReasoningEffort { get; init; }
}

public record MessageDto
{
    public string? Role { get; init; }
    public JsonElement? Content { get; init; }
    public string? ReasoningContent { get; init; }
    public List<ToolCallDto>? ToolCalls { get; init; }
    public string? ToolCallId { get; init; }
}

public record ToolDto(string? Type, JsonObject? Function);
public record ToolCallDto(int? Index, string? Id, string? Type, FunctionCallDto? Function);
public record FunctionCallDto(string? Name, string? Arguments);
public record ResponseFormatDto(string? Type, JsonSchemaDto? JsonSchema);
public record JsonSchemaDto(string? Name, JsonNode? Schema);
public record StreamOptionsDto(bool IncludeUsage);

public record CompletionResponse(string Id, string Object, long Created, string Model, List<ChoiceDto> Choices, UsageDto? Usage);
public record ChoiceDto(int Index, AnswerDto? Message, AnswerDto? Delta, string? FinishReason);
public record AnswerDto
{
    public string? Role { get; init; }
    public string? Content { get; init; }
    public string? ReasoningContent { get; init; }
    public List<ToolCallDto>? ToolCalls { get; init; }
}
public record UsageDto(int PromptTokens, int CompletionTokens, int TotalTokens, PromptDetailsDto PromptTokensDetails, double TokensPerSecond, int ContextLength = 0);
public record PromptDetailsDto(int CachedTokens);

public record ModelListDto(string Object, List<ModelDto> Data);
public record ModelDto(string Id, string Object, string OwnedBy, bool Default, bool Loaded, int ContextLength, bool Thinking, string Architecture, string Quantization, long SizeBytes);

public record AuthConfigDto(string ServerName, string GithubClientId, string CertificateSha256);
public record SignInRequest(string? Code, string? Secret, string? RedirectUri, string? Device);
public record SignInResponse(string AccessToken, string TokenType, string Email, DateTimeOffset ExpiresAt);

public record ErrorDto(ErrorDetailDto? Error);
public record ErrorDetailDto(string? Message, string? Type, string? Code);
