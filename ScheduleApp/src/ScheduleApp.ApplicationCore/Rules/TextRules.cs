using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>Text as it's kept: trimmed, required or not, and no longer than its column.</summary>
public static class TextRules
{
    /// <summary><paramref name="value"/> trimmed; refused when empty or longer than <paramref name="max"/>.</summary>
    public static string Required(string? value, int max, string what)
    {
        var stored = value?.Trim() ?? string.Empty;
        if (stored.Length == 0)
        {
            throw new BusinessRuleException($"Type {what}.");
        }

        return Limited(stored, max, what);
    }

    /// <summary><paramref name="value"/> trimmed, or null when empty; refused when longer than <paramref name="max"/>.</summary>
    public static string? Optional(string? value, int max, string what)
    {
        var stored = value?.Trim();
        return string.IsNullOrEmpty(stored) ? null : Limited(stored, max, what);
    }

    private static string Limited(string stored, int max, string what) =>
        stored.Length <= max ? stored : throw new BusinessRuleException($"{Capitalized(what)} can have at most {max} characters.");

    internal static string Capitalized(string what) => what.Length == 0 ? what : char.ToUpperInvariant(what[0]) + what[1..];
}
