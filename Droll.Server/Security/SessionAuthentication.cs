using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace Droll.Server.Security;

public class SessionAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, SessionStore sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Droll";
    public const string SessionIdClaim = "droll:session";
    public const string DeviceClaim = "droll:device";
    private const string Prefix = "Bearer ";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return Task.FromResult(AuthenticateResult.NoResult());
        var session = sessions.Validate(header[Prefix.Length..].Trim());
        if (session == null)
            return Task.FromResult(AuthenticateResult.Fail("The session is not valid"));

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Email, session.Email),
            new Claim(SessionIdClaim, session.Id),
            new Claim(DeviceClaim, session.Device),
        ], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        return Api.ApiError.Write(Response, StatusCodes.Status401Unauthorized, "invalid_session", "Sign in first. The session is missing, expired or was revoked.");
    }
}
