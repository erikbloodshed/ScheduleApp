namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>What a department's sheet is called in the schedule's workbook: Excel takes 31 characters, and not all of them.</summary>
public static class SheetNames
{
    /// <summary>The sheet of the employees in no department.</summary>
    public const string Unassigned = "Unassigned";

    private const int MaxLength = 31;

    public static string Of(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var safe = string.Concat(name.Select(c => c is '\\' or '/' or '?' or '*' or '[' or ']' or ':' ? ' ' : c));
        return safe.Length > MaxLength ? safe[..MaxLength] : safe;
    }
}
