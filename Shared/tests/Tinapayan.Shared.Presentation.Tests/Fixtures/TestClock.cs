namespace Tinapayan.Shared.Presentation.Tests.Fixtures;

/// <summary>A clock a test sets and moves by hand (<see cref="Advance"/>).</summary>
internal sealed class TestClock(DateTime start) : TimeProvider
{
    public DateTime Now { get; private set; } = start;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Now, DateTimeKind.Unspecified), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Now += by;
}
