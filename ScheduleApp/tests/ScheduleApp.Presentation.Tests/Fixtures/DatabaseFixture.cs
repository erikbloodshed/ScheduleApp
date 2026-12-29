using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Presentation.Tests.Fixtures;

/// <summary>Presentation.Tests' own database, for the screens' states over the use cases in process.</summary>
public sealed class DatabaseFixture() : DatabaseFixtureBase("scheduleapp_test_presentation");

/// <summary>The key Presentation.Tests' database classes share, so they run one at a time against it.</summary>
internal static class DatabaseCollection
{
    public const string Name = "Database";
}
