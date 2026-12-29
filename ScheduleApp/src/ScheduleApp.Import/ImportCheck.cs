using System.Globalization;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Import;

/// <summary>
/// Compares what was read of the earlier database with what the new one has kept: every table's rows, column for column, and
/// what everyone nets in every payroll group.
/// </summary>
internal static class ImportCheck
{
    private const int MostTold = 5;

    // A punch's reason and who entered it are a manual entry's, which has a table of its own.
    private static readonly HashSet<string> NotKept = [nameof(AttendanceLog.Reason), nameof(AttendanceLog.EnteredBy)];

    /// <returns>Whether it's all the same.</returns>
    public static bool Run(AppData earlier, AppData kept, AppSettings settings, TextWriter output)
    {
        var isRight = true;
        output.WriteLine($"{"Rows",-28}{"Earlier",12}{"New",12}");
        foreach (var ((name, before), (_, after)) in earlier.Tables.Zip(kept.Tables))
        {
            var except = before is IReadOnlyList<AttendanceLog> ? NotKept : [];
            var changed = before.Zip(after).Where(pair => Columns.TextOf(pair.First, except) != Columns.TextOf(pair.Second, except)).ToList();
            var isSame = before.Count == after.Count && changed.Count == 0;
            isRight &= isSame;
            output.WriteLine($"{name,-28}{Count(before.Count),12}{Count(after.Count),12}  {(isSame ? "same" : "DIFFERENT")}");
            foreach (var (was, now) in changed.Take(MostTold))
            {
                output.WriteLine($"  was {Columns.TextOf(was, except)}\n  now {Columns.TextOf(now, except)}");
            }
        }

        output.WriteLine();
        output.WriteLine($"{"Net pay of",-28}{"Earlier",16}{"New",16}");
        foreach (var group in earlier.PayrollGroups)
        {
            var (before, after) = (PayrollFigures.NetPaysOf(group, earlier, settings), PayrollFigures.NetPaysOf(group, kept, settings));
            var isSame = before.Count == after.Count && before.All(p => after.GetValueOrDefault(p.Key) == p.Value);
            isRight &= isSame;
            output.WriteLine($"{group.Label,-28}{Pesos(before.Values.Sum()),16}{Pesos(after.Values.Sum()),16}  {(isSame ? $"same, {before.Count} employee{(before.Count == 1 ? string.Empty : "s")}" : "DIFFERENT")}");
        }

        return isRight;
    }

    private static string Count(int count) => count.ToString("N0", CultureInfo.InvariantCulture);

    private static string Pesos(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);
}
