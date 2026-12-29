using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Settings;

/// <summary>Settings → My Account: who is signed in, and their own password (docs/adr/0004).</summary>
public sealed class MyAccountState : ScreenState
{
    private readonly IMyAccount _account;
    private readonly CurrentUserState _current;

    public MyAccountState(IMyAccount account, CurrentUserState current, ILogger logger)
        : base(logger)
    {
        _account = account;
        _current = current;
        ChangePasswordCommand = new ScreenCommand(() => RunSafelyAsync(ChangePasswordAsync));
    }

    public ScreenCommand ChangePasswordCommand { get; }

    public string UserName => _current.User?.UserName ?? string.Empty;

    public string FullName => _current.User?.FullName ?? string.Empty;

    public bool IsAdministrator => _current.IsAdministrator;

    private string _currentPassword = string.Empty;

    public string CurrentPassword
    {
        get => _currentPassword;
        set => RaiseAndSetIfChanged(ref _currentPassword, value ?? string.Empty);
    }

    private string _newPassword = string.Empty;

    public string NewPassword
    {
        get => _newPassword;
        set => RaiseAndSetIfChanged(ref _newPassword, value ?? string.Empty);
    }

    private string _confirmation = string.Empty;

    public string Confirmation
    {
        get => _confirmation;
        set => RaiseAndSetIfChanged(ref _confirmation, value ?? string.Empty);
    }

    private async Task ChangePasswordAsync()
    {
        try
        {
            PasswordRules.EnsureMatches(NewPassword, Confirmation);
            await _account.ChangePasswordAsync(new PasswordChange(CurrentPassword, NewPassword), CancellationToken.None);
            SuccessMessage = "Password changed.";
        }
        finally
        {
            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            Confirmation = string.Empty;
        }
    }
}
