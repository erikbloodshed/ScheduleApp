using ScheduleApp.ApplicationCore.Payroll;

namespace ScheduleApp.Presentation.Payroll;

/// <summary>A printed page's payslips.</summary>
/// <param name="IsWhole">Whether its one payslip has the page to itself, being too long for a quarter of it.</param>
public sealed record PayslipPage(IReadOnlyList<PayrollResult> Slips, bool IsWhole);

/// <summary>Lays payslips out on Letter pages: four to a page, then those too long for a quarter, a page each.</summary>
public static class PayslipPages
{
    private const int SlipsToAPage = 4;

    /// <summary>The lines a quarter page has room for between its margins, less what every payslip has: its headings, totals and signature.</summary>
    internal const int MostLines = 20;

    /// <summary>The letters of a description that fit before its amount; a longer one goes on to another line.</summary>
    private const int LineLetters = 30;

    public static IReadOnlyList<PayslipPage> Of(IReadOnlyList<PayrollResult> results) =>
    [
        .. results.Where(r => LinesOf(r) <= MostLines).Chunk(SlipsToAPage).Select(slips => new PayslipPage(slips, false)),
        .. results.Where(r => LinesOf(r) > MostLines).Select(slip => new PayslipPage([slip], true)),
    ];

    private static int LinesOf(PayrollResult result) =>
        result.ComputedGrossPay.Count + result.ComputedDeductions.Count
        + result.GrossPayAdjustmentGroups.Concat(result.DeductionAdjustmentGroups).Sum(group => group switch
        {
            { Adjustments.Count: 0 } => 0,
            { SingleValueAmount: not null } => 1,
            _ => 1 + group.Adjustments.Sum(line => 1 + (Math.Max(line.Description.Length - 1, 0) / LineLetters)),
        });
}
