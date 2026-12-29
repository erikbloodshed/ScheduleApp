using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Settings;

/// <summary>One area's rights on the Users tab: its boxes, View and Edit.</summary>
public sealed class AreaRightRow(AccessArea area) : ObservableState
{
    public AccessArea Area { get; } = area;

    public string Name { get; } = AccessRules.NameOf(area);

    private bool _canView;

    public bool CanView
    {
        get => _canView;
        set
        {
            RaiseAndSetIfChanged(ref _canView, value);
            if (!value)
            {
                CanEdit = false;
            }
        }
    }

    private bool _canEdit;

    /// <summary>Ticking Edit ticks View: one can't change what one can't see.</summary>
    public bool CanEdit
    {
        get => _canEdit;
        set
        {
            RaiseAndSetIfChanged(ref _canEdit, value);
            if (value)
            {
                CanView = true;
            }
        }
    }
}

/// <summary>
/// Settings → Users, an administrator's alone (docs/adr/0004): the users down the left, the one picked in a form beside
/// them with its rights per area, saved as a whole. Another isn't shown over changes unsaved without asking. A user who has left is made inactive, never deleted.
/// </summary>
public sealed class UsersState : ScreenState, ISettingsForm
{
    private readonly IUserEditor _editor;

    public UsersState(IUserEditor editor, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        NewCommand = new ScreenCommand(async () =>
        {
            if (await MayLeaveFormAsync())
            {
                StartNew();
            }
        });
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasUnsavedChanges);
        DiscardCommand = ScreenCommand.Of(PutBack, () => HasUnsavedChanges);
        Rights = [.. Enum.GetValues<AccessArea>().Select(area => new AreaRightRow(area))];
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand NewCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DiscardCommand { get; }

    private IReadOnlyList<UserDetail> _users = [];

    public IReadOnlyList<UserDetail> Users
    {
        get => _users;
        private set => RaiseAndSetIfChanged(ref _users, value);
    }

    /// <summary>The form's rights, one row per area.</summary>
    public IReadOnlyList<AreaRightRow> Rights { get; }

    private UserDetail? _picked;

    /// <summary>The user the form shows; null for a new one.</summary>
    public UserDetail? Picked
    {
        get => _picked;
        private set => RaiseAndSetIfChanged(ref _picked, value);
    }

    private string _userName = string.Empty;

    public string UserName
    {
        get => _userName;
        set => RaiseAndSetIfChanged(ref _userName, value ?? string.Empty);
    }

    private string _fullName = string.Empty;

    public string FullName
    {
        get => _fullName;
        set => RaiseAndSetIfChanged(ref _fullName, value ?? string.Empty);
    }

    private bool _isAdministrator;

    public bool IsAdministrator
    {
        get => _isAdministrator;
        set => RaiseAndSetIfChanged(ref _isAdministrator, value);
    }

    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    private string _newPassword = string.Empty;

    /// <summary>A new user's password, or an existing one's new password; left empty, theirs stays.</summary>
    public string NewPassword
    {
        get => _newPassword;
        set => RaiseAndSetIfChanged(ref _newPassword, value ?? string.Empty);
    }

    /// <summary>Shows <paramref name="user"/> in the form, as the list has them now, once the one there may be left.</summary>
    public async Task PickAsync(UserDetail user)
    {
        // The one shown already: picking them again leaves what's typed alone.
        if (Picked?.Id != user.Id && await MayLeaveFormAsync())
        {
            Show(Users.FirstOrDefault(u => u.Id == user.Id) ?? user);
        }
    }

    private Task<bool> MayLeaveFormAsync() => AskAboutUnsavedChangesAsync(
        HasUnsavedChanges,
        string.IsNullOrWhiteSpace(FullName) ? "the new user" : FullName.Trim(),
        async () =>
        {
            await SaveCommand.ExecuteAsync();
            return !HasUnsavedChanges;
        },
        () => DiscardCommand.ExecuteAsync());

    private void PutBack()
    {
        if (Picked is { } picked)
        {
            Show(picked);
        }
        else
        {
            StartNew();
        }
    }

    private void Show(UserDetail user)
    {
        Picked = user;
        UserName = user.UserName;
        FullName = user.FullName;
        IsAdministrator = user.IsAdministrator;
        IsActive = user.IsActive;
        NewPassword = string.Empty;
        foreach (var row in Rights)
        {
            var right = user.Rights.FirstOrDefault(r => r.Area == row.Area);
            row.CanView = right?.CanView ?? false;
            row.CanEdit = right?.CanEdit ?? false;
        }
    }

    private void StartNew()
    {
        Picked = null;
        UserName = string.Empty;
        FullName = string.Empty;
        IsAdministrator = false;
        IsActive = true;
        NewPassword = string.Empty;
        foreach (var row in Rights)
        {
            row.CanView = false;
        }
    }

    /// <summary>Whether the form holds edits the user typed: a reload then leaves it alone (docs/adr/0012).</summary>
    public bool HasUnsavedChanges =>
        NewPassword.Length > 0
        || (Picked is { } picked
            ? UserName != picked.UserName || FullName != picked.FullName || IsAdministrator != picked.IsAdministrator
              || IsActive != picked.IsActive || !TickedRights.SequenceEqual(picked.Rights.Where(r => r.CanView).OrderBy(r => r.Area))
            : UserName.Length > 0 || FullName.Length > 0 || IsAdministrator || Rights.Any(r => r.CanView));

    // In the areas' order, the form's.
    private IEnumerable<AreaRight> TickedRights => Rights.Where(r => r.CanView).OrderBy(r => r.Area).Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit));

    // Another PC's save shows in the list at once, and in the form only while nothing is typed there: otherwise the form's
    // Save is refused by the saved-version check, and the user reopens the record to see what was saved.
    private async Task LoadAsync()
    {
        Users = await _editor.ListAsync(CancellationToken.None);
        if (Picked is { } picked && !HasUnsavedChanges && Users.FirstOrDefault(u => u.Id == picked.Id) is { } fresh)
        {
            Show(fresh);
        }
    }

    private async Task SaveAsync()
    {
        var request = new UserSaveRequest(
            Picked?.Id ?? 0, UserName, FullName, IsAdministrator, IsActive,
            [.. TickedRights],
            NewPassword.Length == 0 ? null : NewPassword,
            Picked is { } picked ? SavedVersionRules.OpenedAs(picked.UpdatedAt) : null);
        var id = await _editor.SaveAsync(request, CancellationToken.None);
        Users = await _editor.ListAsync(CancellationToken.None);
        Show(Users.Single(u => u.Id == id));
        SuccessMessage = $"{UserName} is saved.";
    }
}
