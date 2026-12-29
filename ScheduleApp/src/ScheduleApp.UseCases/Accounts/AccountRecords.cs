using ScheduleApp.Domain.Enums;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>A user's right in one area, as the wire carries it and the Users tab shows it.</summary>
public sealed record AreaRight(AccessArea Area, bool CanView, bool CanEdit);

/// <summary>Who is signed in, and what they may do (docs/adr/0004): the app greys out by it, the server checks by it again.</summary>
public sealed record SignedInUser(int Id, string UserName, string FullName, bool IsAdministrator, IReadOnlyList<AreaRight> Rights);

/// <summary>A sign-in: the session's token, sent with every request after it, and who it's for.</summary>
public sealed record SignedIn(string Token, SignedInUser User, int AutoLockMinutes);

/// <param name="PcName">The PC the app runs on, as it names itself: Settings → Sign-Ins lists the sessions by it.</param>
public sealed record SignInRequest(string UserName, string Password, string PcName);

/// <summary>The administrator an empty server's first app creates (docs/plan/server.md).</summary>
public sealed record FirstAdministratorRequest(string UserName, string FullName, string Password, string PcName);

/// <summary>What the sign-in panel needs before anyone signs in: whether the server has its first administrator yet.</summary>
public sealed record SignInStatus(bool NeedsFirstAdministrator);

public sealed record PasswordChange(string CurrentPassword, string NewPassword);

/// <summary>A user as the Users tab lists and edits them.</summary>
public sealed record UserDetail(
    int Id, string UserName, string FullName, bool IsAdministrator, bool IsActive, IReadOnlyList<AreaRight> Rights, DateTime? UpdatedAt);

/// <summary>
/// A user's Save: a new one (Id 0) needs <paramref name="NewPassword"/>; an existing one keeps theirs when it's null.
/// <paramref name="OpenedSavedAt"/> is when the record was saved as the form took it (SavedVersionRules).
/// </summary>
public sealed record UserSaveRequest(
    int Id, string UserName, string FullName, bool IsAdministrator, bool IsActive, IReadOnlyList<AreaRight> Rights,
    string? NewPassword, DateTime? OpenedSavedAt);

/// <summary>A running sign-in, as Settings → Sign-Ins lists them.</summary>
public sealed record SessionInfo(long Id, string UserName, string FullName, string PcName, DateTime StartedAt, DateTime LastSeenAt, bool IsYours);

/// <summary>Settings → Sign-Ins's session hours and auto-lock minutes.</summary>
public sealed record SecuritySettingsDetail(int SessionHours, int AutoLockMinutes);
