namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A new record's save, by the key its form gave it (docs/adr/0021): sent again as its answer was lost, it's told what the
/// first made and makes nothing. Kept <see cref="KeptDays"/> days.
/// </summary>
public sealed class SaveKey
{
    public const int KeptDays = 30;

    public const int ResultMaxLength = 2000;

    public Guid Key { get; set; }

    /// <summary>The SHA-256 of what was sent, and of which step took it: another try with something else in it is no repeat.</summary>
    public byte[] Contents { get; set; } = [];

    /// <summary>What the save answered: the id of the record it made, the ids of several, or a form's number.</summary>
    public string Result { get; set; } = string.Empty;

    public DateTime SavedAt { get; set; }
}
