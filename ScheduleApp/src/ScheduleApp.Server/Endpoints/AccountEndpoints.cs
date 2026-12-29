using ScheduleApp.Server.Sessions;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Endpoints;

/// <summary>
/// Signing in, with no session (docs/plan/server.md), and the signed-in user's own account. The use cases check the rules
/// and the rights; the endpoints only carry their records.
/// </summary>
internal static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccounts(this IEndpointRouteBuilder endpoints)
    {
        var anonymous = endpoints.MapGroup("/api/v1/accounts").AllowAnonymous();
        anonymous.MapGet("/sign-in-status", (ISignIn signIn, CancellationToken ct) => signIn.GetStatusAsync(ct))
            .WithMetadata(new ForTheApp(AlsoUntold: true));
        anonymous.MapPost("/first-administrator", (FirstAdministratorRequest request, ISignIn signIn, CancellationToken ct) =>
            signIn.CreateFirstAdministratorAsync(request, ct));
        anonymous.MapPost("/sign-in", (SignInRequest request, ISignIn signIn, CancellationToken ct) => signIn.SignInAsync(request, ct))
            .WithMetadata(new ForTheApp(AlsoAnother: true));

        var me = endpoints.MapGroup("/api/v1/accounts/me").RequireAuthorization();
        me.MapGet("", (IMyAccount account, CancellationToken ct) => account.GetAsync(ct));
        me.MapPost("/password", async (PasswordChange change, IMyAccount account, CancellationToken ct) =>
        {
            await account.ChangePasswordAsync(change, ct);
            return Results.NoContent();
        });
        me.MapPost("/sign-out", async (IMyAccount account, CancellationToken ct) =>
        {
            await account.SignOutAsync(ct);
            return Results.NoContent();
        }).WithMetadata(new ForTheApp(AlsoUntold: true, AlsoAnother: true));

        var users = endpoints.MapGroup("/api/v1/users").RequireAuthorization();
        users.MapGet("", (IUserEditor editor, CancellationToken ct) => editor.ListAsync(ct));
        users.MapPost("", async (UserSaveRequest request, IUserEditor editor, CancellationToken ct) =>
            new IdResult(await editor.SaveAsync(request, ct)));
        return endpoints;
    }
}
