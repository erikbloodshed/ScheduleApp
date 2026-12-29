using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// Optimistic concurrency for the records a form edits at length (docs/adr/0012). A form's Save says when the record it
/// opened had last been saved (its UpdatedAt as the form took it), and the save is refused if it's been saved since: by
/// another PC, whose save would otherwise be written over unseen. The edits stay on the form, and opening the record again
/// shows what's saved now. A save that says nothing (a new record, or a caller that isn't a form) isn't checked.
/// </summary>
public static class SavedVersionRules
{
    /// <summary>
    /// What a form sends for a saved record it opened with no saved time, one no save has stamped yet: it did open it, so a
    /// save stamped since refuses this one, where null would say nothing was opened. Never stored: a save stamps its own.
    /// </summary>
    public static readonly DateTime NeverSaved = DateTime.MinValue;

    /// <summary>The time a form sends for a saved record it took as saved at <paramref name="savedAt"/>.</summary>
    public static DateTime OpenedAs(DateTime? savedAt) => savedAt ?? NeverSaved;

    /// <summary>
    /// Refuses a save of <paramref name="name"/> when it's been saved since the form opened it: its UpdatedAt stored now,
    /// <paramref name="storedSavedAt"/>, isn't the one the form took, <paramref name="openedSavedAt"/>.
    /// </summary>
    public static void EnsureNotSavedSince(string name, DateTime? storedSavedAt, DateTime? openedSavedAt)
    {
        if (openedSavedAt is not { } opened)
        {
            return;
        }

        DateTime? openedAt = opened == NeverSaved ? null : opened;
        if (storedSavedAt != openedAt)
        {
            throw new SavedSinceException(SavedSinceText(name));
        }
    }

    /// <summary>
    /// A rename or a move from a list, of the record <paramref name="id"/>: refused as the form's Save would be when a form
    /// holds it with unsaved changes (its check among <paramref name="checks"/>). A record no form holds with changes isn't
    /// checked.
    /// </summary>
    public static void EnsureNotSavedSince(IReadOnlyCollection<SavedVersionCheck> checks, int id, string name, DateTime? storedSavedAt)
    {
        foreach (var check in checks)
        {
            if (check.RecordId == id)
            {
                EnsureNotSavedSince(name, storedSavedAt, check.OpenedSavedAt);
            }
        }
    }

    /// <summary>The refusal of a save made over another PC's.</summary>
    public static string SavedSinceText(string name) =>
        $"Someone else saved {name} after you opened it, so your changes weren't saved. They're still on the form: note them, "
        + $"open {name} again without saving to see what was saved, then make yours again.";
}
