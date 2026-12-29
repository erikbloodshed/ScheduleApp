using Tinapayan.Shared.Presentation.Settings;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Settings;

/// <summary>
/// Settings → Sign-Ins, an administrator's alone (docs/plan/server.md): who is signed in where (ending a sign-in), how long a
/// sign-in lasts and when a window locks itself.
/// </summary>
public sealed class ServerSessionsState(IServerSettings settings, IServerLink server, ILogger logger) : SettingsFormState(logger)
{
    public string ServerName => server.ServerName;

    private IReadOnlyList<SessionInfo> _sessions = [];

    public IReadOnlyList<SessionInfo> Sessions
    {
        get => _sessions;
        private set => RaiseAndSetIfChanged(ref _sessions, value);
    }

    private int _sessionHours;

    public int SessionHours
    {
        get => _sessionHours;
        set => RaiseAndSetIfChanged(ref _sessionHours, value);
    }

    private int _autoLockMinutes;

    public int AutoLockMinutes
    {
        get => _autoLockMinutes;
        set => RaiseAndSetIfChanged(ref _autoLockMinutes, value);
    }

    public Task EndSessionAsync(SessionInfo session) => RunSafelyAsync(async () =>
    {
        await settings.EndSessionAsync(session.Id, CancellationToken.None);
        Sessions = await settings.ListSessionsAsync(CancellationToken.None);
        SuccessMessage = $"{session.FullName} signed out on {session.PcName}.";
    });

    protected override object Fields => (SessionHours, AutoLockMinutes);

    protected override async Task ReadAsync()
    {
        Sessions = await settings.ListSessionsAsync(CancellationToken.None);
        var security = await settings.GetSecurityAsync(CancellationToken.None);
        (SessionHours, AutoLockMinutes) = (security.SessionHours, security.AutoLockMinutes);
    }

    protected override async Task WriteAsync()
    {
        await settings.SaveSecurityAsync(new SecuritySettingsDetail(SessionHours, AutoLockMinutes), CancellationToken.None);
        SuccessMessage = "Saved. Applies to new sign-ins.";
    }
}
