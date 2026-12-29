using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Sessions;

/// <summary>The request's user, as SessionAuthentication found them (docs/adr/0004).</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string ItemKey = "ScheduleApp.SignedIn";

    public User User => Current?.User ?? throw new NotSignedInException();

    public long SessionId => Current?.SessionId ?? 0;

    private Signed? Current => accessor.HttpContext?.Items[ItemKey] as Signed;

    internal sealed record Signed(User User, long SessionId);
}
