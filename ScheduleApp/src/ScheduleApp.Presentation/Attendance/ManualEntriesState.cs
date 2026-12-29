using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Attendance;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Attendance;

/// <summary>The manual entries of the period: added, corrected and deleted, and brought in from a workbook or saved as one.</summary>
public sealed class ManualEntriesState : AttendanceScreenState
{
    private readonly CurrentUserState _user;
    private readonly IAttendanceQueries _queries;
    private readonly IPunchEditor _editor;
    private readonly ManualEntryState _entry;

    public ManualEntriesState(AttendanceScope scope, IAttendanceQueries queries, IPunchEditor editor, ManualEntryState entry, CurrentUserState user, ILogger logger)
        : base(scope, logger)
    {
        _user = user;
        (_queries, _editor, _entry) = (queries, editor, entry);
        AddCommand = new ScreenCommand(() => RunSafelyAsync(AddAsync));
        ImportCommand = new ScreenCommand(() => RunSafelyAsync(ImportAsync));
        ExportCommand = new ScreenCommand(() => RunSafelyAsync(ExportAsync), () => Rows.Count > 0);
    }

    public ScreenCommand AddCommand { get; }

    public ScreenCommand ImportCommand { get; }

    public ScreenCommand ExportCommand { get; }

    /// <summary>Output: the rows of the workbook the user chose; null when none was.</summary>
    public Interaction<string, IReadOnlyList<ManualEntryImportRow>?> ChooseWorkbook { get; } = new();

    /// <summary>Output: where the workbook, which can be brought in again, was saved; null when it wasn't.</summary>
    public Interaction<IReadOnlyList<AttendanceLog>, string?> SaveWorkbook { get; } = new();

    public bool MayEdit => _user.CanEdit(AccessArea.Attendance);

    public TableRows<PunchRow> Rows { get; } = [];

    public Task EditAsync(PunchRow row) => RunSafelyAsync(async () =>
    {
        var punch = row.Punch;
        if (await _entry.AskAsync(new(
            punch.Id, punch.EmployeeId, row.Employee, DateOnly.FromDateTime(punch.Timestamp), TimeOnly.FromDateTime(punch.Timestamp), punch.PunchType, punch.Reason)) is not null)
        {
            Ask();
            SuccessMessage = "Manual entry saved.";
        }
    });

    public Task DeleteAsync(PunchRow row) => RunWithConfirmationAsync(
        $"Delete {row.Employee}'s manual entry of {row.Punch.Timestamp:MMM d, h:mm tt}?",
        async () =>
        {
            await _editor.DeleteManualAsync(row.Punch.Id, CancellationToken.None);
            Ask();
            SuccessMessage = "Manual entry deleted.";
        });

    protected override async Task ReadAsync(AttendanceRequest request, CancellationToken cancellationToken)
    {
        var punches = await _queries.ListPunchesAsync(request, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Rows.ReplaceWith(punches.Where(p => p.Source == AttendanceLogSource.Manual).OrderBy(p => p.Timestamp).Select(RowOf));
    }

    private async Task AddAsync()
    {
        var one = Staff.Chosen is [var only] ? only : null;
        if (await _entry.AskAsync(new(0, one?.Pin, one?.DisplayName, Period.To, null, PunchTypeLabel.ClockIn, null)) is not null)
        {
            Ask();
            SuccessMessage = "Manual entry added.";
        }
    }

    private async Task ImportAsync()
    {
        if (await ChooseWorkbook.Handle("Manual Entries") is not { } rows)
        {
            return;
        }

        if (rows.Count == 0)
        {
            throw new BusinessRuleException("That workbook has no manual entries.");
        }

        var count = await _editor.ImportManualAsync(new(rows), CancellationToken.None);
        Ask();
        SuccessMessage = $"{count.Added:N0} new, of {count.Total:N0} entries.";
    }

    private async Task ExportAsync()
    {
        if (await SaveWorkbook.Handle([.. Rows.Select(r => r.Punch)]) is { } path)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)}.";
        }
    }
}
