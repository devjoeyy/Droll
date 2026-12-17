using Droll.Server.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;

namespace Droll.Server.Security;

public class SignInException(string message) : Exception(message);

public class GitHubClient(HttpClient http, SettingsStore settings, ServerLog log)
{
    private record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("error_description")] string? Description);

    private record EmailResponse(
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("verified")] bool Verified);

    public async Task<List<string>> GetVerifiedEmailsAsync(string code, string codeVerifier, string redirectUri, CancellationToken token)
    {
        var current = settings.Current;
        var accessToken = await ExchangeAsync(current, code, codeVerifier, redirectUri, token);
        try
        {
            using var response = await SendAsync(HttpMethod.Get, "https://api.github.com/user/emails?per_page=100", new("Bearer", accessToken), null, token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
                throw new SignInException("GitHub did not let the server read the email addresses of this account. The client has to ask for the scope user:email.");
            response.EnsureSuccessStatusCode();
            var emails = await response.Content.ReadFromJsonAsync<List<EmailResponse>>(token) ?? [];
            return [.. emails.Where(e => e.Verified).Select(e => e.Email)];
        }
        finally
        {
            await DeleteTokenAsync(current, accessToken);
        }
    }

    private async Task<string> ExchangeAsync(ServerSettings current, string code, string codeVerifier, string redirectUri, CancellationToken token)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = current.GitHubClientId,
            ["client_secret"] = current.GitHubClientSecret,
            ["code"] = code,
            ["code_verifier"] = codeVerifier,
            ["redirect_uri"] = redirectUri,
        });
        using var response = await SendAsync(HttpMethod.Post, "https://github.com/login/oauth/access_token", null, content, token);
        if (response.StatusCode == HttpStatusCode.NotFound) throw new SignInException("GitHub does not know this app. Check the client ID in the server's settings.");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TokenResponse>(token);
        return body?.AccessToken ?? throw new SignInException($"GitHub refused the sign in: {body?.Description ?? body?.Error ?? "no reason given"}");
    }

    private async Task DeleteTokenAsync(ServerSettings current, string accessToken)
    {
        try
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{current.GitHubClientId}:{current.GitHubClientSecret}"));
            using var content = JsonContent.Create(new Dictionary<string, string> { ["access_token"] = accessToken });
            using var response = await SendAsync(HttpMethod.Delete, $"https://api.github.com/applications/{Uri.EscapeDataString(current.GitHubClientId)}/token",
                new("Basic", credentials), content, CancellationToken.None);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            log.Warn("auth", $"The GitHub token of a sign in could not be deleted: {e.Message}");
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, AuthenticationHeaderValue? authorization, HttpContent? content, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = authorization;
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd("Droll");
        return await http.SendAsync(request, token);
    }
}

public class GitHubSignIn(GitHubClient gitHub, SettingsStore settings, SessionStore sessions, ServerCertificate certificate, ServerLog log)
{
    public async Task<(string Token, Session Session)> SignInAsync(string code, string secret, string redirectUri, string device, CancellationToken token)
    {
        if (!settings.Current.GitHubConfigured) throw new SignInException("GitHub sign in is not set up on this server yet.");
        if (!IsLoopback(redirectUri)) throw new SignInException("redirect_uri must be a loopback address.");

        var emails = await gitHub.GetVerifiedEmailsAsync(code, SignInProof.CodeVerifier(secret, certificate.Fingerprint), redirectUri, token);
        var email = emails.FirstOrDefault(settings.Current.IsAllowed);
        if (email == null)
        {
            log.Warn("auth", $"Refused a GitHub account on '{Clean(device)}': none of its {emails.Count} verified emails is on the allow-list");
            throw new SignInException("This GitHub account is not allowed to use this server.");
        }

        var result = sessions.Create(email, Clean(device));
        log.Info("auth", $"{email} signed in on '{result.Session.Device}'");
        return result;
    }

    private static bool IsLoopback(string redirectUri) =>
        Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;

    private static string Clean(string text)
    {
        text = new string([.. text.Where(c => !char.IsControl(c))]).Trim();
        return text.Length == 0 ? "unknown" : text.Length > 60 ? text[..60] : text;
    }
}
