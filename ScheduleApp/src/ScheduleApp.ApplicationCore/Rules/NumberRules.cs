using System.Globalization;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>Numbers as they're kept: in range, and to the four decimals of their columns.</summary>
public static class NumberRules
{
    /// <summary>No amount, rate or number of minutes goes past it: a slip of the keyboard is refused before it's worked with.</summary>
    public const decimal Largest = 99_999_999m;

    public const decimal HoursInADay = 24m;

    private const int Decimals = 4;

    /// <summary><paramref name="value"/>, refused when it's below 0 or past <paramref name="max"/>.</summary>
    public static decimal NotNegative(decimal value, string what, decimal max = Largest) =>
        value < 0 ? throw new BusinessRuleException($"{TextRules.Capitalized(what)} can't be less than 0.") : Kept(value, what, max);

    /// <inheritdoc cref="NotNegative(decimal, string, decimal)"/>
    public static decimal? NotNegative(decimal? value, string what, decimal max = Largest) =>
        value is { } given ? NotNegative(given, what, max) : null;

    /// <summary><paramref name="value"/>, refused when it isn't above 0 or is past <paramref name="max"/>.</summary>
    public static decimal Positive(decimal value, string what, decimal max = Largest) =>
        Kept(value, what, max) is > 0 and var kept ? kept : throw new BusinessRuleException($"{TextRules.Capitalized(what)} must be more than 0.");

    private static decimal Kept(decimal value, string what, decimal max) =>
        value > max
            ? throw new BusinessRuleException($"{TextRules.Capitalized(what)} can be {max.ToString("#,0", CultureInfo.InvariantCulture)} at most.")
            : Math.Round(value, Decimals, MidpointRounding.AwayFromZero);
}
