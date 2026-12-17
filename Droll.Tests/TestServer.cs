using Droll.Server;
using Droll.Server.Api;
using Droll.Server.Configuration;
using Droll.Server.Inference;
using Droll.Server.Models;
using Droll.Server.Security;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Droll.Tests;

public class FakeGitHub : HttpMessageHandler
{
    public record Login(string CodeChallenge, string RedirectUri, params (string Email, bool Verified)[] Emails);

    private readonly Dictionary<string, Login> _tokens = [];

    public Dictionary<string, Login> Codes { get; } = [];
    public bool Down { get; set; }
    public bool KnowsApp { get; set; } = true;
    public bool EmailScope { get; set; } = true;
    public int LiveTokens => _tokens.Count;
    public int IssuedTokens { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (Down) throw new HttpRequestException("no route to host");
        Assert.NotEmpty(request.Headers.UserAgent);
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(token);
        switch ($"{request.Method} {request.RequestUri!.GetLeftPart(UriPartial.Path)}")
        {
            case "POST https://github.com/login/oauth/access_token":
                if (!KnowsApp) return Json(HttpStatusCode.NotFound, new { error = "Not Found" });
                var form = System.Web.HttpUtility.ParseQueryString(body);
                Assert.Equal(("client", "secret"), (form["client_id"], form["client_secret"]));
                if (!Codes.Remove(form["code"]!, out var login) || login.RedirectUri != form["redirect_uri"] || login.CodeChallenge != SignInProof.CodeChallenge(form["code_verifier"]!))
                    return Json(HttpStatusCode.OK, new { error = "bad_verification_code", error_description = "The code passed is incorrect or expired." });
                var issued = $"gho_{++IssuedTokens}";
                _tokens[issued] = login;
                return Json(HttpStatusCode.OK, new { access_token = issued, scope = "user:email", token_type = "bearer" });

            case "GET https://api.github.com/user/emails":
                if (!EmailScope) return Json(HttpStatusCode.NotFound, new { message = "Not Found" });
                return Json(HttpStatusCode.OK, _tokens[request.Headers.Authorization!.Parameter!].Emails.Select(e => new { email = e.Email, verified = e.Verified, primary = false }));

            case "DELETE https://api.github.com/applications/client/token":
                Assert.Equal("Basic " + Convert.ToBase64String("client:secret"u8), request.Headers.Authorization!.ToString());
                Assert.True(_tokens.Remove((string)JsonNode.Parse(body)!["access_token"]!));
                return new HttpResponseMessage(HttpStatusCode.NoContent);

            default:
                throw new InvalidOperationException($"Unexpected request: {request.Method} {request.RequestUri}");
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status) { Content = JsonContent.Create(body) };
}

public sealed class TestServer : IAsyncLifetime
{
    public const string AllowedEmail = "owner@example.com";
    public static string? ModelPath => Environment.GetEnvironmentVariable("DROLL_TEST_MODEL");

    private static readonly object NativeLock = new();
    private static bool _nativeReady;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N"));
    private ServerCertificate _certificate = null!;
    private ApiHost _host = null!;

    public SettingsStore Settings { get; private set; } = null!;
    public SessionStore Sessions { get; private set; } = null!;
    public ModelManager Models { get; private set; } = null!;
    public FakeGitHub GitHub { get; } = new();
    public string Fingerprint => _certificate.Fingerprint;
    public string ModelId => Path.GetFileNameWithoutExtension(ModelPath)!;
    public int Port { get; private set; }

    public async Task InitializeAsync()
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        Settings = new SettingsStore(_directory);
        Settings.Update(s => s with
        {
            Port = Port,
            GitHubClientId = "client",
            GitHubClientSecret = "secret",
            AllowedEmails = [AllowedEmail],
            ModelsDirectory = ModelPath == null ? "" : Path.GetDirectoryName(ModelPath)!,
        });
        var log = new ServerLog(_directory);
        var library = new ModelLibrary(Settings, log);
        if (ModelPath != null)
        {
            lock (NativeLock)
            {
                if (!_nativeReady) NativeRuntime.Initialize(true, log);
                _nativeReady = true;
            }
            library.Refresh();
            foreach (var model in library.Models) Settings.UpdateModel(model.Id, o => o with { ContextSize = 16384 });
        }
        _certificate = new ServerCertificate(_directory);
        Sessions = new SessionStore(Settings);
        Models = new ModelManager(library, Settings, log);
        _host = new ApiHost(Settings, library, Models, Sessions, new GitHubSignIn(new GitHubClient(new HttpClient(GitHub), Settings, log), Settings, Sessions, _certificate, log), _certificate, log);
        await _host.RestartAsync();
        Assert.Equal("", _host.Error);
    }

    public async Task DisposeAsync()
    {
        await Models.DisposeAsync();
        await _host.StopAsync();
    }

    public HttpClient CreateClient(bool signedIn = true)
    {
        var client = new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate!.GetCertHashString(HashAlgorithmName.SHA256) == Fingerprint,
        }) { BaseAddress = new Uri($"https://localhost:{Port}"), Timeout = TimeSpan.FromMinutes(5) };
        if (signedIn) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Sessions.Create(AllowedEmail, "test").Token);
        return client;
    }

    public static async Task<JsonNode> ChatAsync(HttpClient client, JsonObject request)
    {
        using var response = await client.PostAsJsonAsync("/v1/chat/completions", request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonNode.Parse(body)!;
    }

    public static async Task<List<JsonNode>> StreamAsync(HttpClient client, JsonObject request)
    {
        request["stream"] = true;
        using var message = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions") { Content = JsonContent.Create(request) };
        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead);
        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        var chunks = new List<JsonNode>();
        while (true)
        {
            var line = await reader.ReadLineAsync();
            if (line == null) break;
            if (!line.StartsWith("data: ")) continue;
            if (line == "data: [DONE]") return chunks;
            chunks.Add(JsonNode.Parse(line[6..])!);
        }
        throw new InvalidOperationException("The stream ended without [DONE]");
    }
}

public sealed class ModelFactAttribute : FactAttribute
{
    public ModelFactAttribute()
    {
        if (TestServer.ModelPath == null) Skip = "Set DROLL_TEST_MODEL to a GGUF file to run this test";
    }
}
