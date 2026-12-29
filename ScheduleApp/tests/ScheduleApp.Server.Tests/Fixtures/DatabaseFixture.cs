using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Server.Tests.Fixtures;

/// <summary>Server.Tests' own database.</summary>
public sealed class DatabaseFixture() : DatabaseFixtureBase("scheduleapp_test_server");

/// <summary>The key Server.Tests' database classes share, so they run one at a time against it.</summary>
internal static class DatabaseCollection
{
    public const string Name = "Database";
}
