using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Droll.Server.Models;

public record HubRepository(string Id, long Downloads, long Likes, string Architecture, long Parameters, int MaxContext, bool Gated);
public record HubFile(string Path, long Size, string? Sha256);
public record HubVariant(string Repository, string Name, HubFile[] Files)
{
    public long Size => Files.Sum(f => f.Size);
    public string Quantization => ModelInfo.QuantizationOf(Name);
}

public partial class HuggingFaceClient(HttpClient http, Configuration.SettingsStore settings)
{
    private record Gguf([property: JsonPropertyName("architecture")] string? Architecture, [property: JsonPropertyName("total")] long Total, [property: JsonPropertyName("context_length")] long ContextLength);
    private record Repo([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("downloads")] long Downloads, [property: JsonPropertyName("likes")] long Likes,
        [property: JsonPropertyName("gated")] JsonElement Gated, [property: JsonPropertyName("gguf")] Gguf? Gguf);
    private record Lfs([property: JsonPropertyName("oid")] string Oid);
    private record TreeEntry([property: JsonPropertyName("type")] string Type, [property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("size")] long Size, [property: JsonPropertyName("lfs")] Lfs? Lfs);

    private const string Root = "https://huggingface.co";

    public async Task<List<HubRepository>> SearchAsync(string query, CancellationToken token)
    {
        var url = $"{Root}/api/models?filter=gguf&search={Uri.EscapeDataString(query)}&sort=downloads&direction=-1&limit=50"
            + string.Concat(new[] { "downloads", "likes", "gated", "gguf" }.Select(f => $"&expand[]={f}"));
        using var response = await SendAsync(url, null, token);
        var repos = await response.Content.ReadFromJsonAsync<List<Repo>>(token) ?? [];
        return [.. repos.Select(r => new HubRepository(r.Id, r.Downloads, r.Likes, r.Gguf?.Architecture ?? "", r.Gguf?.Total ?? 0,
            (int)Math.Min(int.MaxValue, r.Gguf?.ContextLength ?? 0), r.Gated.ValueKind == JsonValueKind.String))];
    }

    public async Task<List<HubVariant>> ListVariantsAsync(string repository, CancellationToken token)
    {
        if (!RepositoryName().IsMatch(repository)) throw new ArgumentException($"'{repository}' is not a repository name.");
        using var response = await SendAsync($"{Root}/api/models/{repository}/tree/main?recursive=true", null, token);
        var entries = await response.Content.ReadFromJsonAsync<List<TreeEntry>>(token) ?? [];
        return GroupVariants(repository, entries.Where(e => e.Type == "file").Select(e => new HubFile(e.Path, e.Size, e.Lfs?.Oid)));
    }

    public static List<HubVariant> GroupVariants(string repository, IEnumerable<HubFile> files)
    {
        var variants = new List<HubVariant>();
        var models = files.Where(f => f.Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && !ModelLibrary.IsCompanion(f.Path));
        foreach (var group in models.GroupBy(f => ModelLibrary.SplitName().Replace(f.Path[..^5], "$1")))
        {
            var parts = group.OrderBy(f => f.Path, StringComparer.Ordinal).ToArray();
            variants.Add(new HubVariant(repository, Path.GetFileName(group.Key), parts));
        }
        return [.. variants.OrderBy(v => v.Size)];
    }

    public Task<HttpResponseMessage> OpenAsync(string repository, string path, long offset, CancellationToken token) =>
        SendAsync($"{Root}/{repository}/resolve/main/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}", offset, token);

    private async Task<HttpResponseMessage> SendAsync(string url, long? offset, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
        var hubToken = settings.Current.HuggingFaceToken;
        if (hubToken.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", hubToken);

        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.IsSuccessStatusCode) return response;
        var status = response.StatusCode;
        response.Dispose();
        throw new HttpRequestException(status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Hugging Face wants you to accept this model's terms on its website and to set an access token in Settings.",
            HttpStatusCode.NotFound => "Hugging Face does not have that.",
            HttpStatusCode.TooManyRequests => "Hugging Face is limiting requests, try again in a few minutes.",
            _ => $"Hugging Face answered {(int)status}."
        }, null, status);
    }

    [GeneratedRegex(@"^[\w.-]+/[\w.-]+$")]
    public static partial Regex RepositoryName();
}
