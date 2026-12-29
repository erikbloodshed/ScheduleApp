using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Import;

/// <summary>What everyone paid in a payroll group nets, by Employee ID, from the punches and the lines, as the Payroll screen has it.</summary>
internal static class PayrollFigures
{
    public static IReadOnlyDictionary<int, decimal> NetPaysOf(PayrollRun group, AppData data, AppSettings settings)
    {
        var (from, to) = (group.PeriodStart, group.PeriodEnd);
        List<Holiday> holidays = [.. data.Holidays.Where(h => h.Date >= PayrollCalculator.HolidaysFrom(from) && h.Date <= to)];
        var firstDay = PayrollCalculator.AttendanceFrom(from, to, holidays);
        var pins = data.PayrollGroupEmployees.Where(e => e.PayrollRunId == group.Id).Select(e => e.EmployeeId).ToHashSet();
        var employees = data.Employees.Where(e => pins.Contains(e.Pin)).ToDictionary(e => e.Pin);
        var windows = data.FlexibleSegments.ToLookup(s => s.ScheduleEntryId);
        var slots = data.PairingSlots.ToLookup(s => s.DayPunchPairingId);

        var days = AttendanceRun.ScheduleRange(firstDay, to, settings.Attendance);
        List<ScheduleEntry> entries = [.. data.ScheduleEntries.Where(e => employees.ContainsKey(e.EmployeeId) && e.Date >= days.From && e.Date <= days.To)];
        foreach (var entry in entries)
        {
            (entry.Employee, entry.FlexibleSegments) = (employees[entry.EmployeeId], [.. windows[entry.Id].OrderBy(s => s.TimeIn)]);
        }

        var times = AttendanceRun.PunchRange(firstDay, to, entries, settings.Attendance);
        var punches = data.Punches.Concat(data.ManualEntries.Select(m => m.ToAttendanceLog()))
            .Where(p => employees.ContainsKey(p.EmployeeId) && p.Timestamp >= times.From && p.Timestamp <= times.To);
        var pairedDays = AttendanceRun.PairingRange(firstDay, to);
        List<DayPunchPairing> pairings = [.. data.Pairings.Where(p => employees.ContainsKey(p.EmployeeId) && p.Date >= pairedDays.From && p.Date <= pairedDays.To)];
        foreach (var pairing in pairings)
        {
            pairing.Slots = [.. slots[pairing.Id]];
        }

        var worked = AttendanceRun.Calculate(entries, [.. punches], pairings, settings.Attendance, firstDay, to).Summaries.ToLookup(s => s.EmployeeId);
        var lines = data.PayrollLines.Where(l => l.PeriodStart == from && l.PeriodEnd == to).ToLookup(l => l.EmployeeId);
        var waived = data.UndertimeWaivers.Where(w => w.PeriodStart == from && w.PeriodEnd == to).Select(w => w.EmployeeId).ToHashSet();
                return employees.Values.ToDictionary(e => e.Pin, employee =>
        {
            List<AttendanceSummary> own = [.. worked[employee.Pin]];
            List<PayrollAdjustment> saved = [.. lines[employee.Pin]];
            var usual = UsualLines.ChangesFor(employee, settings.Payroll, own, saved, from, to, holidays);
            saved.RemoveAll(line => usual.Any(u => u.Id == line.Id));
            return PayrollCalculator.Calculate(employee, settings.Payroll, own, [.. saved, .. usual], from, to, waived.Contains(employee.Pin), holidays).NetPay;
        });
    }
}
