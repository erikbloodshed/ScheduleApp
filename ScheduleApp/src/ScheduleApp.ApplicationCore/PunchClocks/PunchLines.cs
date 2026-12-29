using System.Globalization;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.PunchClocks;

/// <summary>What was read of a punch clock's text, and how many lines had an ID that's no number, so nobody's.</summary>
public sealed record ReadPunches(IReadOnlyList<AttendanceLog> Punches, int NotANumber);

/// <summary>
/// The punches in the text a clock writes, a line each with tabs between: what it uploads (ID, time, type, …), and the
/// attlog.dat it puts on a USB stick (ID, time, clock, type, …). A line that's neither is left out.
/// </summary>
public static class PunchLines
{
    public static ReadPunches ReadUpload(string text, string serialNumber) => Read(text, typeAt: 2, AttendanceLogSource.Adms, serialNumber);

    public static ReadPunches ReadFile(string text) => Read(text, typeAt: 3, AttendanceLogSource.File, serialNumber: null);

    private static ReadPunches Read(string text, int typeAt, AttendanceLogSource source, string? serialNumber)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<AttendanceLog> punches = [];
        var notANumber = 0;
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\t');
            if (fields.Length < 2 || !DateTime.TryParse(fields[1].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                continue;
            }

            if (!int.TryParse(fields[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var pin))
            {
                notANumber++;
                continue;
            }

            punches.Add(new()
            {
                EmployeeId = pin,
                Timestamp = time,
                PunchType = fields.Length > typeAt && int.TryParse(fields[typeAt].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var type) ? type : 0,
                Source = source,
                DeviceSerialNumber = serialNumber,
            });
        }

        return new(punches, notANumber);
    }
}
