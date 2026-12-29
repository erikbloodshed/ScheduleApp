using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Attendance;
using Tinapayan.Shared.Components.Controls;

namespace ScheduleApp.Components.Files;

/// <summary>The manual entries as a workbook, which can be brought in again, or made in Excel to start with.</summary>
public static class ManualEntryWorkbook
{
    private const string SheetName = "Manual Entries";
    private const string Id = "Id";
    private const string Date = "Date";
    private const string Time = "Time";
    private const string Type = "Punch Type";
    private const string Reason = "Reason";
    private const string EnteredBy = "Entered By";

    public static byte[] Build(IReadOnlyList<AttendanceLog> entries) => ExcelWorkbook.Build(ExcelSheet.Of<AttendanceLog>(
        SheetName,
        entries,
        new(Id, e => e.EmployeeId, "0"),
        new(Date, e => e.Timestamp.Date, Xls.Day),
        new(Time, e => e.Timestamp.TimeOfDay.TotalDays, "h:mm:ss AM/PM"),
        new(Type, e => PunchTypeLabel.ToText(e.PunchType)),
        new(Reason, e => e.Reason),
        new(EnteredBy, e => e.EnteredBy)));

    public static IReadOnlyList<ManualEntryImportRow> Read(Stream stream) => Xls.Read(stream, workbook =>
    {
        var reader = new SheetReader(SheetReader.SheetOf(workbook, SheetName), Id, Date, Time, Type, Reason);
        List<ManualEntryImportRow> rows = [];
        while (reader.Next())
        {
            var pin = reader.RequiredWhole(Id);
            var date = reader.Required(reader.Date(Date), Date) ?? default;
            var time = reader.Required(reader.Time(Time), Time) ?? default;
            var type = reader.RequiredText(Type);
            var isIn = type.Equals(PunchTypeLabel.ToText(PunchTypeLabel.ClockIn), StringComparison.OrdinalIgnoreCase);
            if (type.Length > 0 && !isIn && !type.Equals(PunchTypeLabel.ToText(PunchTypeLabel.ClockOut), StringComparison.OrdinalIgnoreCase))
            {
                reader.Refuse($"{Type} \"{type}\" isn't Clock In or Clock Out.");
            }

            rows.Add(new(pin, date.ToDateTime(time), isIn ? PunchTypeLabel.ClockIn : PunchTypeLabel.ClockOut, reader.RequiredText(Reason), reader.Text(EnteredBy)));
        }

        reader.Finish();
        return rows;
    });
}
