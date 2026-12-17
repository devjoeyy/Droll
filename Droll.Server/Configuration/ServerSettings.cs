namespace Droll.Server.Configuration;

public record ServerSettings
{
    public int Port { get; init; } = 5443;
    public bool AllowRemoteConnections { get; init; }

    public string GitHubClientId { get; init; } = "";
    public string GitHubClientSecret { get; init; } = "";
    public string[] AllowedEmails { get; init; } = [];
    public int SessionDays { get; init; } = 30;

    public string HuggingFaceToken { get; init; } = "";
    public string ModelsDirectory { get; init; } = "";
    public string DefaultModel { get; init; } = "";
    public int MaxLoadedModels { get; init; } = 1;
    public int IdleUnloadMinutes { get; init; } = 30;
    public bool UseGpu { get; init; } = true;

    public bool Snow { get; init; } = true;

    public Dictionary<string, ModelOptions> Models { get; init; } = [];

    public bool GitHubConfigured => GitHubClientId.Length > 0 && GitHubClientSecret.Length > 0 && AllowedEmails.Length > 0;
    public ModelOptions OptionsFor(string modelId) => Models.TryGetValue(modelId, out var options) ? options : new ModelOptions();
    public bool IsAllowed(string email) => AllowedEmails.Contains(email, StringComparer.OrdinalIgnoreCase);
}

public record ModelOptions
{
    public const int AutoGpuLayers = -1;
    public const int AutoContext = 0;

    public int ContextSize { get; init; } = AutoContext;
    public int GpuLayers { get; init; } = AutoGpuLayers;
    public bool Thinking { get; init; } = true;
    public float Temperature { get; init; } = 0.6f;
    public float TopP { get; init; } = 0.95f;
    public int TopK { get; init; } = 20;
    public int MaxOutputTokens { get; init; } = 8192;

    public bool SameLoadOptions(ModelOptions other) => ContextSize == other.ContextSize && GpuLayers == other.GpuLayers;
}
