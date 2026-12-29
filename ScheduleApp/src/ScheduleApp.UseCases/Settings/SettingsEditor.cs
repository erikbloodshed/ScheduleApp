using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using Tinapayan.Shared.Core.Interfaces;

namespace ScheduleApp.UseCases.Settings;

/// <summary>
/// The settings every PC shares. Anyone signed in reads the attendance's and the payroll's, as the schedule's dialog shows
/// what a day falls back on; the punch clock's, with its comm key, takes the right to Settings, as changing any does.
/// Each goes back with the UpdatedAt it was read with, and is refused when someone saved it since.
/// </summary>
public interface ISettingsEditor
{
    Task<AttendancePolicy> GetAttendanceAsync(CancellationToken cancellationToken);

    Task SaveAttendanceAsync(AttendancePolicy policy, CancellationToken cancellationToken);

    Task<PayrollPolicy> GetPayrollAsync(CancellationToken cancellationToken);

    Task SavePayrollAsync(PayrollPolicy policy, CancellationToken cancellationToken);

    Task<PunchClockSettings> GetPunchClockAsync(CancellationToken cancellationToken);

    Task SavePunchClockAsync(PunchClockSettings settings, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISettingsEditor"/>
internal sealed class SettingsEditor(IUnitOfWork unitOfWork, ISettingsRepository settings, ICurrentUser current, IChangeFeed changes) : ISettingsEditor
{
    public Task<AttendancePolicy> GetAttendanceAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        return settings.GetAttendancePolicyAsync(cancellationToken);
    }

    public Task<PayrollPolicy> GetPayrollAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        return settings.GetPayrollPolicyAsync(cancellationToken);
    }

    public Task<PunchClockSettings> GetPunchClockAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Settings);
        return settings.GetPunchClockAsync(cancellationToken);
    }

    public Task SaveAttendanceAsync(AttendancePolicy policy, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        SettingsRules.Normalize(policy);
        return SaveAsync(
            "the attendance settings", policy.UpdatedAt, async () => (await settings.GetAttendancePolicyAsync(cancellationToken)).UpdatedAt,
            () => settings.SaveAsync(policy, cancellationToken), cancellationToken);
    }

    public Task SavePayrollAsync(PayrollPolicy policy, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        SettingsRules.Normalize(policy);
        return SaveAsync(
            "the payroll settings", policy.UpdatedAt, async () => (await settings.GetPayrollPolicyAsync(cancellationToken)).UpdatedAt,
            () => settings.SaveAsync(policy, cancellationToken), cancellationToken);
    }

    public Task SavePunchClockAsync(PunchClockSettings settingsToSave, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        SettingsRules.Normalize(settingsToSave);
        return SaveAsync(
            "the punch clock's settings", settingsToSave.UpdatedAt, async () => (await settings.GetPunchClockAsync(cancellationToken)).UpdatedAt,
            () => settings.SaveAsync(settingsToSave, cancellationToken), cancellationToken);
    }

    private async Task SaveAsync(
        string what, DateTime? openedSavedAt, Func<Task<DateTime?>> storedSavedAt, Func<Task> save, CancellationToken cancellationToken)
    {
        await unitOfWork.RunAsync(
            async () =>
            {
                SavedVersionRules.EnsureNotSavedSince(what, await storedSavedAt(), SavedVersionRules.OpenedAs(openedSavedAt));
                await save();
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Settings, 0);
    }
}
