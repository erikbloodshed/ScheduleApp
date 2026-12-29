using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Settings;

/// <summary>
/// Settings → Backups, an administrator's alone (docs/adr/0020): the server's backups, one taken now, and the second folder the
/// automatic ones are copied to.
/// </summary>
public sealed class ServerBackupsState : ScreenState
{
    private readonly IServerSettings _settings;

    public ServerBackupsState(IServerSettings settings, ILogger logger)
        : base(logger)
    {
        _settings = settings;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        BackUpCommand = new ScreenCommand(() => RunSafelyAsync(BackUpAsync));
        SaveCopyFolderCommand = new ScreenCommand(() => RunSafelyAsync(() => SetCopyFolderAsync(CopyFolder)));
        StopCopyingCommand = new ScreenCommand(() => RunSafelyAsync(() => SetCopyFolderAsync(null)), () => BackupStatus?.CopyFolder is not null);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand BackUpCommand { get; }

    /// <summary>Sets the folder typed as the second one, and copies the newest automatic backup there now.</summary>
    public ScreenCommand SaveCopyFolderCommand { get; }

    /// <summary>Stops copying automatic backups anywhere else. What was copied stays.</summary>
    public ScreenCommand StopCopyingCommand { get; }

    private IReadOnlyList<BackupFile> _backups = [];

    public IReadOnlyList<BackupFile> Backups
    {
        get => _backups;
        private set => RaiseAndSetIfChanged(ref _backups, value);
    }

    private BackupStatus? _backupStatus;

    /// <summary>How the server's backups stand (docs/adr/0020); null until read.</summary>
    public BackupStatus? BackupStatus
    {
        get => _backupStatus;
        private set
        {
            if (RaiseAndSetIfChanged(ref _backupStatus, value))
            {
                StopCopyingCommand.Refresh();
            }
        }
    }

    private string _copyFolder = string.Empty;

    /// <summary>The second folder as typed: a path on the server's PC, which this one may not see.</summary>
    public string CopyFolder
    {
        get => _copyFolder;
        set => RaiseAndSetIfChanged(ref _copyFolder, value ?? string.Empty);
    }

    private async Task LoadAsync()
    {
        Show(await _settings.GetBackupStatusAsync(CancellationToken.None));
        Backups = await _settings.ListBackupsAsync(CancellationToken.None);
    }

    private async Task BackUpAsync()
    {
        var file = await _settings.BackUpNowAsync(CancellationToken.None);
        Backups = await _settings.ListBackupsAsync(CancellationToken.None);
        SuccessMessage = $"Backed up, as {file}.";
    }

    private async Task SetCopyFolderAsync(string? folder)
    {
        var status = await _settings.SetBackupCopyFolderAsync(folder, CancellationToken.None);
        Show(status, typed: true);
        SuccessMessage = status switch
        {
            { CopyFolder: null } => "Copying stopped. Existing copies are kept.",
            { CopyProblem: null } => $"Automatic backups are also copied to {status.CopyFolder}, starting with the newest.",
            _ => null,
        };
    }

    // A folder being typed is left alone when the server's backups change meanwhile.
    private void Show(BackupStatus status, bool typed = false)
    {
        if (typed || CopyFolder == (BackupStatus?.CopyFolder ?? string.Empty))
        {
            CopyFolder = status.CopyFolder ?? string.Empty;
        }

        BackupStatus = status;
    }
}
