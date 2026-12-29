using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Infrastructure.Tests.Fixtures;

/// <summary>Infrastructure.Tests' own database.</summary>
public sealed class DatabaseFixture() : DatabaseFixtureBase("scheduleapp_test_infrastructure");

/// <summary>The key Infrastructure.Tests' database classes share, so they run one at a time against it.</summary>
internal static class DatabaseCollection
{
    public const string Name = "Database";
}
