using System.Globalization;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using ScheduleApp.UseCases.Saving;
using ScheduleApp.UseCases.Wire;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Attendance;

/// <summary>
/// Typing in the punches a clock hasn't got, bringing in a clock's file, and pairing a flexible day's punches by hand, for
/// who may change Attendance. A clock's own punches are never changed.
/// </summary>
public interface IPunchEditor
{
    /// <summary>Adds or saves a manual entry; its id. It's entered by who's signed in.</summary>
    Task<int> SaveManualAsync(ManualEntryRequest request, CancellationToken cancellationToken);

    Task DeleteManualAsync(int id, CancellationToken cancellationToken);

    /// <summary>Brings in a workbook's manual entries, all of them or none; those here already are left as they are.</summary>
    Task<ImportCount> ImportManualAsync(ManualEntryImportRequest request, CancellationToken cancellationToken);

    /// <summary>Brings in the punches of a clock's file; those here already are left as they are.</summary>
    Task<ImportCount> ImportFileAsync(PunchImportRequest request, CancellationToken cancellationToken);

    /// <summary>Pairs a flexible day's punches as given, in place of pairing them by time.</summary>
    Task SavePairingAsync(PairingSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Lets go of a day's pairing, so its punches are paired by time again.</summary>
    Task ResetPairingAsync(int pin, DateOnly date, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPunchEditor"/>
internal sealed class PunchEditor(
    IUnitOfWork unitOfWork,
    IPunchRepository punches,
    IEmployeeRepository employees,
    IScheduleRepository schedule,
    SaveOnce saveOnce,
    ICurrentUser current,
    IChangeFeed changes) : IPunchEditor
{
    public async Task<int> SaveManualAsync(ManualEntryRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Attendance);
        var entry = new ManualAttendanceLog
        {
            Id = request.Id,
            EmployeeId = request.Pin,
            Timestamp = request.Timestamp,
            PunchType = request.PunchType,
            Reason = request.Reason ?? string.Empty,
            EnteredBy = current.User.FullName,
        };
        ManualEntryRules.Normalize(entry);
        var movedFrom = 0;
        var id = await saveOnce.RunAsync(
            request.Id == 0 ? request.Key : null,
            "manual entry",
            request,
            AttendanceWireJson.Default.ManualEntryRequest,
            async made => await punches.FindManualAsync(made, cancellationToken) is not null,
            async () =>
            {
                if (await employees.FindByPinAsync(request.Pin, cancellationToken) is null)
                {
                    throw new BusinessRuleException($"Employee ID {request.Pin} is nobody's. Select an employee.");
                }

                if (request.Id != 0)
                {
                    var saved = await punches.FindManualAsync(request.Id, cancellationToken)
                        ?? throw new BusinessRuleException("That entry isn't there any more. It may have been deleted on another PC.");
                    movedFrom = saved.EmployeeId;
                }

                return await punches.SaveManualAsync(entry, cancellationToken);
            },
            cancellationToken);
        Publish(movedFrom != 0 && movedFrom != request.Pin ? 0 : request.Pin);
        return id;
    }

    public async Task DeleteManualAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Attendance);
        var entry = await punches.FindManualAsync(id, cancellationToken);
        await punches.DeleteManualAsync(id, cancellationToken);
        Publish(entry?.EmployeeId ?? 0);
    }

    public async Task<ImportCount> ImportManualAsync(ManualEntryImportRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Attendance);
        List<ManualAttendanceLog> entries = [.. request.Rows.Select(row => new ManualAttendanceLog
        {
            EmployeeId = row.Pin,
            Timestamp = row.Timestamp,
            PunchType = row.PunchType,
            Reason = row.Reason,
            EnteredBy = string.IsNullOrWhiteSpace(row.EnteredBy) ? current.User.FullName : row.EnteredBy,
        })];
        entries.ForEach(ManualEntryRules.Normalize);
        List<int> pins = [.. entries.Select(e => e.EmployeeId).Distinct()];
        var added = await unitOfWork.RunAsync(
            async () =>
            {
                var known = (await employees.ListByPinsAsync(pins, cancellationToken)).Select(e => e.Pin).ToHashSet();
                return pins.Find(pin => !known.Contains(pin)) is var nobody and not 0
                    ? throw new BusinessRuleException($"Employee ID {nobody} is nobody's.")
                    : await punches.AddNewManualAsync(entries, cancellationToken);
            },
            cancellationToken);
        Publish(0);
        return new(entries.Count, added);
    }

    public async Task<ImportCount> ImportFileAsync(PunchImportRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Attendance);
        var added = await punches.AddNewAsync(
            [.. request.Lines.Select(line => new AttendanceLog
            {
                EmployeeId = line.Pin, Timestamp = line.Timestamp, PunchType = line.PunchType, Source = AttendanceLogSource.File,
            })],
            cancellationToken);
        Publish(0);
        return new(request.Lines.Count, added);
    }

    public async Task SavePairingAsync(PairingSaveRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Attendance);
        if (request.Places.GroupBy(p => new PunchKey(p.PunchId, p.IsManualPunch)).Any(g => g.Count() > 1))
        {
            throw new BusinessRuleException("A punch is there twice: it can be in one place only.");
        }

        // The stretches are numbered from 0 with none left out, whatever rows were left empty between them.
        List<int> stretches = [.. request.Places.Select(p => p.SegmentIndex).Distinct().Order()];
        await unitOfWork.RunAsync(
            async () =>
            {
                if (await schedule.ListAsync(request.Date, request.Date, [request.Pin], cancellationToken) is not [{ ScheduleType: ScheduleType.Flexible }])
                {
                    throw new BusinessRuleException(
                        $"{request.Date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)} isn't a flexible day any more, so its punches aren't paired by hand.");
                }

                await punches.SavePairingAsync(
                    new DayPunchPairing
                    {
                        EmployeeId = request.Pin,
                        Date = request.Date,
                        EditedBy = current.User.FullName,
                        Slots = [.. request.Places.OrderBy(p => p.SegmentIndex).ThenBy(p => p.Role).Select(p => new DayPunchPairingSlot
                        {
                            PunchId = p.PunchId, IsManualPunch = p.IsManualPunch, SegmentIndex = stretches.IndexOf(p.SegmentIndex), Role = p.Role,
                        })],
                    },
                    cancellationToken);
                return true;
            },
            cancellationToken);
        Publish(request.Pin);
    }

    public async Task ResetPairingAsync(int pin, DateOnly date, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Attendance);
        await punches.DeletePairingAsync(pin, date, cancellationToken);
        Publish(pin);
    }

    private void Publish(int pin) => changes.Published(ChangeArea.Punches, pin);
}
