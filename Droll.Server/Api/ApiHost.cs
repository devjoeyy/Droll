using Droll.Server.Configuration;
using Droll.Server.Inference;
using Droll.Server.Models;
using Droll.Server.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using System.Threading.RateLimiting;

namespace Droll.Server.Api;

public class ApiHost(SettingsStore settings, ModelLibrary library, ModelManager models, SessionStore sessions, GitHubSignIn signIn, ServerCertificate certificate, ServerLog log)
{
    private readonly SemaphoreSlim _lock = new(1);
    private WebApplication? _app;

    public bool Running => _app != null;
    public string Error { get; private set; } = "";
    public string[] Addresses { get; private set; } = [];

    public async Task RestartAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await StopCoreAsync();
            var current = settings.Current;
            var app = Build(current.Port, current.AllowRemoteConnections);
            try
            {
                await app.StartAsync();
            }
            catch (Exception e)
            {
                await app.DisposeAsync();
                Error = e is IOException ? $"Port {current.Port} is already in use" : e.Message;
                log.Error("web", "The server could not start", e);
                return;
            }
            _app = app;
            Error = "";
            Addresses = [$"https://localhost:{current.Port}", .. current.AllowRemoteConnections ? NetworkAddresses.Local().Select(a => $"https://{a}:{current.Port}") : []];
            log.Info("web", $"Listening on {string.Join(", ", Addresses)}");
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await StopCoreAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        if (_app == null) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await _app.StopAsync(limit.Token);
        await _app.DisposeAsync();
        _app = null;
        Addresses = [];
    }

    private WebApplication Build(int port, bool anyAddress)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders().AddProvider(log);
        builder.Services.AddSingleton<IHostLifetime, NoLifetime>();
        builder.Services.AddSingleton(sessions);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = Json.Options.PropertyNamingPolicy;
            o.SerializerOptions.DefaultIgnoreCondition = Json.Options.DefaultIgnoreCondition;
            o.SerializerOptions.Encoder = Json.Options.Encoder;
        });
        builder.Services.AddAuthentication(SessionAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthentication>(SessionAuthentication.SchemeName, null);
        builder.Services.AddAuthorization();
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("sign-in", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress, _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
        });
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            void Https(Microsoft.AspNetCore.Server.Kestrel.Core.ListenOptions listen) => listen.UseHttps(certificate.Certificate);
            if (anyAddress) kestrel.ListenAnyIP(port, Https);
            else kestrel.ListenLocalhost(port, Https);
        });

        var app = builder.Build();
        app.UseExceptionHandler(error => error.Run(context =>
        {
            var status = context.Features.Get<IExceptionHandlerFeature>()?.Error is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError;
            return ApiError.Write(context.Response, status, status < 500 ? "invalid_request" : "internal_error", status < 500 ? "The request could not be read." : "Something went wrong, the server log has the details.");
        }));
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/auth/config", () => new AuthConfigDto(Environment.MachineName, settings.Current.GitHubClientId, certificate.Fingerprint));
        app.MapPost("/auth/github", SignInAsync).RequireRateLimiting("sign-in");

        var api = app.MapGroup("").RequireAuthorization();
        api.MapPost("/auth/logout", (ClaimsPrincipal user) =>
        {
            sessions.Revoke(user.FindFirstValue(SessionAuthentication.SessionIdClaim)!);
            return Results.NoContent();
        });
        api.MapGet("/v1/models", () => new ModelListDto("list", [.. library.Models.Select(Describe)]));
        api.MapPost("/v1/chat/completions", new ChatEndpoint(models, library).HandleAsync);
        return app;
    }

    private async Task<IResult> SignInAsync(SignInRequest request, CancellationToken token)
    {
        if (string.IsNullOrEmpty(request.Code) || string.IsNullOrEmpty(request.Secret) || string.IsNullOrEmpty(request.RedirectUri))
            return Results.Json(ApiError.Create(400, "invalid_request", "code, secret and redirect_uri are required."), Json.Options, statusCode: 400);
        try
        {
            var (accessToken, session) = await signIn.SignInAsync(request.Code, request.Secret, request.RedirectUri, request.Device ?? "", token);
            return Results.Json(new SignInResponse(accessToken, "Bearer", session.Email, session.ExpiresAt), Json.Options);
        }
        catch (SignInException e)
        {
            return Results.Json(ApiError.Create(403, "sign_in_refused", e.Message), Json.Options, statusCode: 403);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
        {
            log.Error("auth", "GitHub could not be reached", e);
            return Results.Json(ApiError.Create(502, "github_unreachable", "The server could not reach GitHub."), Json.Options, statusCode: 502);
        }
    }

    private ModelDto Describe(ModelInfo m)
    {
        var loaded = models.IsLoaded(m.Id);
        return new ModelDto(m.Id, "model", "droll", m.Id == library.Default?.Id, loaded, models.ContextFor(m), m.CanThink, m.Architecture, m.Quantization, m.SizeBytes);
    }

    private class NoLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
