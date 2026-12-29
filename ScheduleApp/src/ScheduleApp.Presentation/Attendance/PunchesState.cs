using ScheduleApp.ApplicationCore.PunchClocks;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.PunchClocks;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Attendance;

/// <summary>
/// The punch records: every punch of the period, the clocks' and the manual entries. More are brought in from the file a clock
/// writes to a USB stick, or fetched from the clock.
/// </summary>
public sealed class PunchesState : AttendanceScreenState
{
    private readonly CurrentUserState _user;
    private readonly IAttendanceQueries _queries;
    private readonly IPunchEditor _editor;
    private readonly IPunchClocks _clocks;

    public PunchesState(AttendanceScope scope, IAttendanceQueries queries, IPunchEditor editor, IPunchClocks clocks, CurrentUserState user, ILogger logger)
        : base(scope, logger)
    {
        _user = user;
        (_queries, _editor, _clocks) = (queries, editor, clocks);
        ImportCommand = new ScreenCommand(() => RunSafelyAsync(ImportAsync));
        FetchCommand = new ScreenCommand(() => RunSafelyAsync(FetchAsync));
        ExportCommand = new ScreenCommand(() => RunSafelyAsync(() => ExportToExcelAsync("Punch Records")), () => Rows.Count > 0);
    }

    public ScreenCommand ImportCommand { get; }

    public ScreenCommand FetchCommand { get; }

    public ScreenCommand ExportCommand { get; }

    /// <summary>Output: the text of the clock's file the user chose; null when none was.</summary>
    public Interaction<string, string?> ChooseFile { get; } = new();

    public bool MayImport => _user.CanEdit(AccessArea.Attendance);

    public bool MayFetch => _user.CanEdit(AccessArea.PunchClocks);

    public TableRows<PunchRow> Rows { get; } = [];

    protected override async Task ReadAsync(AttendanceRequest request, CancellationToken cancellationToken)
    {
        var punches = await _queries.ListPunchesAsync(request, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Rows.ReplaceWith(punches.OrderBy(p => p.Timestamp).Select(RowOf));
    }

    private async Task ImportAsync()
    {
        if (await ChooseFile.Handle("Punch clock file") is not { } text)
        {
            return;
        }

        var read = PunchLines.ReadFile(text);
        if (read.Punches.Count == 0)
        {
            throw new BusinessRuleException("That file has no punches: pick the one the clock wrote to the USB stick, such as 1_attlog.dat.");
        }

        var count = await _editor.ImportFileAsync(
            new([.. read.Punches.Select(p => new PunchFileLine(p.EmployeeId, p.Timestamp, p.PunchType))]), CancellationToken.None);
        Ask();
        SuccessMessage = Told(count.Total, count.Added, read.NotANumber);
    }

    private async Task FetchAsync()
    {
        var fetched = await _clocks.FetchAsync(CancellationToken.None);
        Ask();
        SuccessMessage = $"{(fetched.Name.Length > 0 ? fetched.Name : "The clock")}: {Told(fetched.Total, fetched.Added, fetched.NotANumber)}";
    }

    private static string Told(int total, int added, int left) =>
        $"{added:N0} new, of {total:N0} punches.{(left > 0 ? $" {left:N0} left out, their ID on the clock being no number." : null)}";
}
