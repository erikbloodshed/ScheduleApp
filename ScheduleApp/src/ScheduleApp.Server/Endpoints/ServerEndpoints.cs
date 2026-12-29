using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Status;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Endpoints;

/// <summary>Settings' Sign-Ins, Backups and About (docs/plan/server.md): the sessions, the session hours and auto-lock, the backups, and what About tells of the server.</summary>
internal static class ServerEndpoints
{
    public static IEndpointRouteBuilder MapServerSettings(this IEndpointRouteBuilder endpoints)
    {
        var server = endpoints.MapGroup("/api/v1/server").RequireAuthorization();
        server.MapGet("/about", (IServerAbout about, CancellationToken ct) => about.GetAsync(ct));
        server.MapGet("/sessions", (IServerSettings settings, CancellationToken ct) => settings.ListSessionsAsync(ct));
        server.MapPost("/sessions/{id:long}/end", async (long id, IServerSettings settings, CancellationToken ct) =>
        {
            await settings.EndSessionAsync(id, ct);
            return Results.NoContent();
        });
        server.MapGet("/security", (IServerSettings settings, CancellationToken ct) => settings.GetSecurityAsync(ct));
        server.MapPut("/security", async (SecuritySettingsDetail detail, IServerSettings settings, CancellationToken ct) =>
        {
            await settings.SaveSecurityAsync(detail, ct);
            return Results.NoContent();
        });
        server.MapGet("/backups", (IServerSettings settings, CancellationToken ct) => settings.ListBackupsAsync(ct));
        server.MapPost("/backups", async (IServerSettings settings, CancellationToken ct) => new TextResult(await settings.BackUpNowAsync(ct)));
        server.MapGet("/backups/status", (IServerSettings settings, CancellationToken ct) => settings.GetBackupStatusAsync(ct));
        server.MapPost("/backups/copy-folder", (BackupCopyFolder copy, IServerSettings settings, CancellationToken ct) => settings.SetBackupCopyFolderAsync(copy.Folder, ct));
        return endpoints;
    }
}
