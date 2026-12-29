namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A person who signs in to ScheduleApp (docs/adr/0004-each-person-signs-in.md), with their rights per area. The password itself
/// is never kept, only a salted PBKDF2 hash of it, with the salt and the iterations it was made with (PasswordRules). A user
/// who has left is made inactive, never deleted, so what they signed keeps their name. At least one active administrator
/// always remains (UserRules).
/// </summary>
public sealed class User
{
    public const int UserNameMaxLength = 100;
    public const int FullNameMaxLength = 100;

    public int Id { get; set; }

    /// <summary>What they sign in with: unique ignoring case.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The name forms show for what they did.</summary>
    public string FullName { get; set; } = string.Empty;

    public byte[] PasswordHash { get; set; } = [];

    public byte[] PasswordSalt { get; set; } = [];

    public int PasswordIterations { get; set; }

    /// <summary>When the password was last set, local time.</summary>
    public DateTime? PasswordChangedAt { get; set; }

    /// <summary>Every right in every area, and Users, which only an administrator manages.</summary>
    public bool IsAdministrator { get; set; }

    /// <summary>Can sign in; one who has left is made inactive.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>When it was last saved, local time: what a form's Save sends back (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }

    public List<UserAccessRight> Rights { get; set; } = [];
}
