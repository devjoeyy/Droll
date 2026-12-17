using Droll.Client.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Droll.Client.Connection;

public class ServerException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public class SessionEndedException() : Exception("The session on the server has ended. Sign in again.");

public class ServerUnreachableException(string message, Exception? inner = null) : Exception(message, inner);

public class CertificateChangedException(string expected, string actual) : Exception("The server shows a different certificate than before.")
{
    public string Expected { get; } = expected;
    public string Actual { get; } = actual;
}

public abstract record StreamEvent;
public record PromptRead(int Done, int Total) : StreamEvent;
public record AnswerPart(AnswerDto Delta) : StreamEvent;
public record AnswerEnd(string Reason) : StreamEvent;
public record AnswerUsage(UsageDto Usage) : StreamEvent;

public sealed class ServerClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _fingerprint;
    private volatile string _wrongFingerprint = "";

    public ServerClient(Uri address, string fingerprint, string token = "")
    {
        Address = address;
        _fingerprint = fingerprint;
        _http = CreateHttp(address, actual =>
        {
            var same = string.Equals(actual, fingerprint, StringComparison.OrdinalIgnoreCase);
            _wrongFingerprint = same ? "" : actual;
            return same;
        });
        if (token.Length > 0) _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public Uri Address { get; }

    public static ServerClient For(SavedServer server) => new(new Uri(server.Address), server.Fingerprint, ClientStore.Unprotect(server.Token));

    public static async Task<(AuthConfigDto Config, string Fingerprint)> DiscoverAsync(Uri address, CancellationToken token)
    {
        var fingerprint = "";
        using var http = CreateHttp(address, actual =>
        {
            fingerprint = actual;
            return true;
        });
        try
        {
            using var response = await http.GetAsync("/auth/config", token);
            var config = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<AuthConfigDto>(Json.Options, token) : null;
            return (config ?? throw new ServerUnreachableException($"{address.Authority} answers, but it is not a Droll server."), fingerprint);
        }
        catch (JsonException)
        {
            throw new ServerUnreachableException($"{address.Authority} answers, but it is not a Droll server.");
        }
        catch (Exception e) when (IsConnectionProblem(e, token))
        {
            throw Unreachable(address, e);
        }
    }

    private static HttpClient CreateHttp(Uri address, Func<string, bool> accept) => new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(8),
        UseProxy = false,
        AllowAutoRedirect = false,
        UseCookies = false,
        SslOptions = new SslClientAuthenticationOptions
        {
            RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate != null && accept(certificate.GetCertHashString(HashAlgorithmName.SHA256)),
        },
    }) { BaseAddress = address, Timeout = Timeout.InfiniteTimeSpan };

    public async Task<AuthConfigDto> GetConfigAsync(CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, "/auth/config");
        using var response = await SendAsync(message, token);
        return await response.Content.ReadFromJsonAsync<AuthConfigDto>(Json.Options, token) ?? throw new ServerException("invalid_answer", "The server sent an empty answer.");
    }

    public async Task<SignInResponse> SignInAsync(SignInRequest request, CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/auth/github") { Content = JsonContent.Create(request, options: Json.Options) };
        using var response = await SendAsync(message, token);
        return await response.Content.ReadFromJsonAsync<SignInResponse>(Json.Options, token) ?? throw new ServerException("invalid_answer", "The server sent an empty answer.");
    }

    public async Task SignOutAsync(CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/auth/logout");
        using var response = await SendAsync(message, token);
    }

    public async Task<List<ModelDto>> GetModelsAsync(CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, "/v1/models");
        using var response = await SendAsync(message, token);
        return (await response.Content.ReadFromJsonAsync<ModelListDto>(Json.Options, token))?.Data ?? [];
    }

    public async IAsyncEnumerable<StreamEvent> ChatAsync(CompletionRequest request, [EnumeratorCancellation] CancellationToken token)
    {
        request = request with { Stream = true, StreamOptions = new StreamOptionsDto(true) };
        using var message = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions") { Content = JsonContent.Create(request, options: Json.Options) };
        using var response = await SendAsync(message, token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(token));
        while (true)
        {
            string? line;
            try
            {
                line = await reader.ReadLineAsync(token);
            }
            catch (IOException e) when (!token.IsCancellationRequested)
            {
                throw new ServerUnreachableException("The connection to the server broke off.", e);
            }
            if (line == null) throw new ServerUnreachableException("The server stopped in the middle of the answer.");
            if (line.StartsWith(": prompt "))
            {
                var numbers = line[": prompt ".Length..].Split('/');
                if (numbers.Length == 2 && int.TryParse(numbers[0], out var done) && int.TryParse(numbers[1], out var total)) yield return new PromptRead(done, total);
                continue;
            }
            if (!line.StartsWith("data: ")) continue;
            var data = line["data: ".Length..];
            if (data == "[DONE]") yield break;
            var error = data.StartsWith("{\"error\"") ? JsonSerializer.Deserialize<ErrorDto>(data, Json.Options)?.Error : null;
            if (error != null)
                throw new ServerException(error.Code ?? "", error.Message ?? "The server failed.");

            var chunk = JsonSerializer.Deserialize<CompletionResponse>(data, Json.Options)!;
            foreach (var choice in chunk.Choices ?? [])
            {
                if (choice.Delta != null) yield return new AnswerPart(choice.Delta);
                if (choice.FinishReason != null) yield return new AnswerEnd(choice.FinishReason);
            }
            if (chunk.Usage != null) yield return new AnswerUsage(chunk.Usage);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);
        }
        catch (Exception e) when (IsConnectionProblem(e, token))
        {
            var actual = _wrongFingerprint;
            if (actual.Length > 0) throw new CertificateChangedException(_fingerprint, actual);
            throw Unreachable(Address, e);
        }
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw new SessionEndedException();
            ErrorDetailDto? error = null;
            try
            {
                error = (await response.Content.ReadFromJsonAsync<ErrorDto>(Json.Options, token))?.Error;
            }
            catch (JsonException)
            {
            }
            if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new ServerException("too_many_requests", "Too many attempts. Wait a minute and try again.");
            throw new ServerException(error?.Code ?? "", error?.Message ?? $"The server answered with the status {(int)response.StatusCode}.");
        }
    }

    private static bool IsConnectionProblem(Exception e, CancellationToken token)
    {
        var timedOut = e is OperationCanceledException && !token.IsCancellationRequested;
        return timedOut || e is HttpRequestException or IOException;
    }
    private static ServerUnreachableException Unreachable(Uri address, Exception e) => new($"Nothing answers at {address.Authority}. Is the Droll server running?", e);

    public void Dispose() => _http.Dispose();
}
