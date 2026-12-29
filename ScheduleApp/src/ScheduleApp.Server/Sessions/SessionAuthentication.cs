using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Sessions;

/// <summary>
/// A request's session (docs/plan/server.md): the bearer token it came with, looked up by its hash among the running
/// sessions, whose user then makes the request. A request with none, or with one that has ended, isn't signed in, and an
/// endpoint that needs a session answers it 401 (ApiErrors).
/// </summary>
internal sealed class SessionAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ISessionRepository sessions,
    TimeProvider clock) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session";

    /// <summary>How long a session's last-seen time may lag before a request moves it on.</summary>
    private static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // A hub's WebSocket can't carry a header from every client: SignalR sends its token in the query instead.
        var header = Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim()
            : Request.Path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase) ? Request.Query["access_token"].ToString()
            : string.Empty;
        if (token.Length == 0)
        {
            return AuthenticateResult.NoResult();
        }

        var now = clock.GetLocalNow().DateTime;
        var session = await sessions.FindRunningAsync(SessionTokens.HashOf(token), now, Context.RequestAborted);
        if (session?.User is not { } user)
        {
            return AuthenticateResult.Fail("The session has ended.");
        }

        if (now - session.LastSeenAt > TouchEvery)
        {
            await sessions.TouchAsync(session.Id, now, Context.RequestAborted);
        }

        Context.Items[HttpCurrentUser.ItemKey] = new HttpCurrentUser.Signed(user, session.Id);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
