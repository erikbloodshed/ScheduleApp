namespace ScheduleApp.UseCases.Wire;

/// <summary>The headers of the wire's own, beside HTTP's.</summary>
public static class WireHeaders
{
    /// <summary>The version of the app that asks, on each of its requests: ScheduleApp Server answers only its own (docs/adr/0002).</summary>
    public const string AppVersion = "X-App-Version";
}
