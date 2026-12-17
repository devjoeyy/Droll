using Droll.Server.Security;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Droll.Tests;

public class SignInTests(TestServer server) : IClassFixture<TestServer>
{
    private const string Secret = "a-secret-only-the-client-knows";
    private const string Redirect = "http://127.0.0.1:51234/";

    private async Task<HttpResponseMessage> SignInAsync(string email, bool verified = true, string? fingerprint = null, string redirect = Redirect)
    {
        var challenge = SignInProof.CodeChallenge(SignInProof.CodeVerifier(Secret, fingerprint ?? server.Fingerprint));
        server.GitHub.Codes["code"] = new(challenge, redirect, ("other@example.com", true), (email, verified));
        using var client = server.CreateClient(signedIn: false);
        return await client.PostAsJsonAsync("/auth/github", new { code = "code", secret = Secret, redirect_uri = redirect, device = "laptop" });
    }

    private static async Task RefusedAsync(HttpResponseMessage response, string reason, HttpStatusCode status = HttpStatusCode.Forbidden)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Contains(reason, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Only_the_allowed_account_gets_in()
    {
        var gitHub = server.GitHub;
        await RefusedAsync(await SignInAsync("stranger@example.com"), "not allowed");
        await RefusedAsync(await SignInAsync(TestServer.AllowedEmail, verified: false), "not allowed");
        Assert.Equal(2, gitHub.IssuedTokens);
        await RefusedAsync(await SignInAsync(TestServer.AllowedEmail, fingerprint: "00FF"), "incorrect or expired");
        await RefusedAsync(await SignInAsync(TestServer.AllowedEmail, redirect: "https://evil.example.com/"), "loopback");
        Assert.Equal(2, gitHub.IssuedTokens);

        gitHub.EmailScope = false;
        await RefusedAsync(await SignInAsync(TestServer.AllowedEmail), "user:email");
        gitHub.EmailScope = true;
        gitHub.KnowsApp = false;
        await RefusedAsync(await SignInAsync(TestServer.AllowedEmail), "client ID");
        gitHub.KnowsApp = true;
        gitHub.Down = true;
        await RefusedAsync(await SignInAsync(TestServer.AllowedEmail), "github_unreachable", HttpStatusCode.BadGateway);
        gitHub.Down = false;
        Assert.Empty(server.Sessions.Snapshot());

        using var accepted = await SignInAsync(TestServer.AllowedEmail.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(0, gitHub.LiveTokens);
        var token = (string)(await accepted.Content.ReadFromJsonAsync<JsonObject>())!["access_token"]!;

        using var client = server.CreateClient(signedIn: false);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/v1/models")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/v1/models")).StatusCode);
    }

    [Fact]
    public async Task Everything_else_needs_a_session()
    {
        using var client = server.CreateClient(signedIn: false);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/v1/models")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/v1/chat/completions", new { })).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "droll_guess");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/v1/models")).StatusCode);
    }

    [Fact]
    public async Task The_config_does_not_leak_the_secret()
    {
        using var client = server.CreateClient(signedIn: false);
        var config = await client.GetStringAsync("/auth/config");
        Assert.Contains(server.Fingerprint, config);
        Assert.DoesNotContain("secret", config);
        Assert.DoesNotContain(TestServer.AllowedEmail, config);
    }
}
