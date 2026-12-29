using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.App;

/// <summary>
/// How ScheduleApp Server's backups stand, for the banners across an administrator's window (docs/adr/0020): read as they sign in,
/// and again whenever the server says its backups have changed or the line to it comes back. Nobody else is told, as
/// nobody else can put it right.
/// </summary>
public sealed class BackupWatchState : ObservableState, IDisposable
{
    private readonly IServerSettings _settings;
    private readonly IChangeNotices _notices;
    private readonly CurrentUserState _user;
    private readonly ILogger _logger;

    public BackupWatchState(IServerSettings settings, IChangeNotices notices, CurrentUserState user, ILogger logger)
    {
        _settings = settings;
        _notices = notices;
        _user = user;
        _logger = logger;
        _notices.Changed += OnChanged;
        _notices.Reconnected += OnReconnected;
        _user.Changed += OnUserChanged;
    }

    private string? _warning;

    /// <summary>That backups have stopped, or the newest won't restore; null while all is well.</summary>
    public string? Warning { get => _warning; private set => RaiseAndSetIfChanged(ref _warning, value); }

    private bool _needsCopyFolder;

    /// <summary>Whether every backup is on the server's PC only, with no second folder for them.</summary>
    public bool NeedsCopyFolder { get => _needsCopyFolder; private set => RaiseAndSetIfChanged(ref _needsCopyFolder, value); }

    /// <summary>Reads it again; nothing for anyone but an administrator. A failure is logged, the banners left as they were.</summary>
    public async Task RefreshAsync()
    {
        if (!_user.IsAdministrator)
        {
            (Warning, NeedsCopyFolder) = (null, false);
            return;
        }

        try
        {
            var status = await _settings.GetBackupStatusAsync(CancellationToken.None);
            (Warning, NeedsCopyFolder) = (status.Warning, status is { IsDaily: true, CopyFolder: null });
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "How the server's backups stand couldn't be read");
        }
    }

    private void OnChanged(ChangeArea area, long id)
    {
        if (area is ChangeArea.ServerSettings or ChangeArea.Users)
        {
            _ = RefreshAsync();
        }
    }

    private void OnReconnected() => _ = RefreshAsync();

    private void OnUserChanged() => _ = RefreshAsync();

    public void Dispose()
    {
        _notices.Changed -= OnChanged;
        _notices.Reconnected -= OnReconnected;
        _user.Changed -= OnUserChanged;
    }
}
