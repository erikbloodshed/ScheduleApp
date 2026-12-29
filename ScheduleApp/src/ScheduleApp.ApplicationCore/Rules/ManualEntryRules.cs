using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>A punch typed in, as it's kept: a clock-in or a clock-out, with why.</summary>
public static class ManualEntryRules
{
    /// <summary>Checks <paramref name="entry"/> and tidies it in place. With no reason given it says what it is, as the form offers.</summary>
    public static void Normalize(ManualAttendanceLog entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.PunchType is not (PunchTypeLabel.ClockIn or PunchTypeLabel.ClockOut))
        {
            throw new BusinessRuleException("A manual entry is a clock-in or a clock-out.");
        }

        if (entry.Timestamp == default)
        {
            throw new BusinessRuleException("Give the entry a date and a time.");
        }

        entry.Reason = TextRules.Optional(entry.Reason, ManualAttendanceLog.ReasonMaxLength, "the reason") ?? PunchTypeLabel.ToText(entry.PunchType);
        entry.EnteredBy = TextRules.Required(entry.EnteredBy, ManualAttendanceLog.EnteredByMaxLength, "who entered it");
    }
}
