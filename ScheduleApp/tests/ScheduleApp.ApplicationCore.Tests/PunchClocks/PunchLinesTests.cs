using AwesomeAssertions;
using ScheduleApp.ApplicationCore.PunchClocks;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.PunchClocks;

/// <summary>PunchLines: a clock's upload and its attlog.dat, which has the punch's type a column later.</summary>
public class PunchLinesTests
{
    [Test]
    public void An_upload_has_the_type_third_and_the_clock_it_came_from()
    {
        var read = PunchLines.ReadUpload("7\t2026-06-15 08:01:02\t0\t1\t0\r\n8\t2026-06-15 17:00:00\t1\t1\t0\n", "CLOCK1");

        read.Punches.Select(p => (p.EmployeeId, p.Timestamp, p.PunchType)).Should().Equal((7, new(2026, 6, 15, 8, 1, 2), 0), (8, new(2026, 6, 15, 17, 0, 0), 1));
        read.Punches.Should().OnlyContain(p => p.Source == AttendanceLogSource.Adms && p.DeviceSerialNumber == "CLOCK1");
    }

    [Test]
    public void The_stick_file_has_the_type_fourth_and_pads_its_numbers()
    {
        var read = PunchLines.ReadFile("        7\t2026-06-15 17:00:00\t1\t1\t1\t0\n");

        var punch = read.Punches.Should().ContainSingle().Which;
        (punch.EmployeeId, punch.PunchType, punch.Source).Should().Be((7, 1, AttendanceLogSource.File));
    }

    [Test]
    public void A_line_thats_no_punch_is_left_out_and_an_ID_thats_no_number_counted()
    {
        var read = PunchLines.ReadUpload("OPLOG 4\n\nA7\t2026-06-15 08:00:00\t0\n7\tyesterday\t0\n-7\t2026-06-15 08:00:00\t0\n7\t2026-06-15 08:00:00", "CLOCK1");

        (read.Punches.Count, read.NotANumber, read.Punches[0].PunchType).Should().Be((1, 2, 0));
    }
}
