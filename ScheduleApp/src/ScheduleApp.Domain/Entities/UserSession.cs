namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A sign-in on one PC (docs/plan/server.md): a random token the app sends with every request, of which only its SHA-256
/// hash is kept. It ends when its time is up, when the user signs out, when an administrator ends it, or when the user is
/// made inactive.
/// </summary>
public sealed class UserSession
{
    public const int PcNameMaxLength = 100;
    public const int TokenHashLength = 32;

    public long Id { get; set; }

    public byte[] TokenHash { get; set; } = [];

    public int UserId { get; set; }

    public User? User { get; set; }

    /// <summary>The PC the app signed in from, as it names itself.</summary>
    public string PcName { get; set; } = string.Empty;

    public DateTime StartedAt { get; set; }

    /// <summary>When a request last came with it, moved on at most once a minute.</summary>
    public DateTime LastSeenAt { get; set; }

    /// <summary>When it runs out, however recently it was used.</summary>
    public DateTime EndsAt { get; set; }

    /// <summary>When it was ended early: signed out, or ended by an administrator; null while it runs.</summary>
    public DateTime? EndedAt { get; set; }
}
