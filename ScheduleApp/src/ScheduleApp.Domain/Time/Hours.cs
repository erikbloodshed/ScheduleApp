namespace ScheduleApp.Domain.Time;

/// <summary>
/// Lengths of time as hours and back, in decimal: an hour figure that ends in pay is never a binary fraction, whose noise
/// moves a tie at the second decimal to the wrong centavo.
/// </summary>
public static class Hours
{
    /// <summary>The hours in <paramref name="span"/>, to the tick.</summary>
    public static decimal Of(TimeSpan span) => (decimal)span.Ticks / TimeSpan.TicksPerHour;

    /// <summary>The span of so many hours, to the nearest tick.</summary>
    public static TimeSpan Span(decimal hours) => Ticks(hours * TimeSpan.TicksPerHour);

    /// <summary>The span of so many minutes, to the nearest tick.</summary>
    public static TimeSpan Minutes(decimal minutes) => Ticks(minutes * TimeSpan.TicksPerMinute);

    private static TimeSpan Ticks(decimal ticks) => TimeSpan.FromTicks((long)Math.Round(ticks, 0, MidpointRounding.AwayFromZero));
}
