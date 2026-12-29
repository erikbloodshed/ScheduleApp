namespace ScheduleApp.Domain.Entities;

/// <summary>
/// How long a sign-in lasts and how soon an idle window locks itself, for every PC (Settings → Sign-Ins). One row at most
/// (<see cref="SingletonId"/>); no row reads as the defaults.
/// </summary>
public sealed class SecuritySettings
{
    public const int SingletonId = 1;
    public const int DefaultSessionHours = 12;
    public const int DefaultAutoLockMinutes = 15;

    public int Id { get; set; } = SingletonId;

    /// <summary>Hours a sign-in lasts before the app asks for the password again.</summary>
    public int SessionHours { get; set; } = DefaultSessionHours;

    /// <summary>Minutes without a key, click or scroll before a window locks itself; 0 for never.</summary>
    public int AutoLockMinutes { get; set; } = DefaultAutoLockMinutes;
}
