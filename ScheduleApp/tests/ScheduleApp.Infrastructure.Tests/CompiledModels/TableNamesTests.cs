using AwesomeAssertions;

namespace ScheduleApp.Infrastructure.Tests.CompiledModels;

/// <summary>
/// Every table is named in the plural, snake_case (attendance_logs, not attendance_log). An entity with no DbSet of its own
/// takes its class's name unless its configuration names the table. No database.
/// </summary>
public class TableNamesTests
{
    [Test]
    public void Every_table_is_named_in_the_plural()
    {
        using var dbContext = new ScheduleAppDbContext(ScheduleAppDbContext.CreateOptions("Host=unused"));

        var singular = dbContext.Model.GetEntityTypes()
            .Select(e => Microsoft.EntityFrameworkCore.RelationalEntityTypeExtensions.GetTableName(e))
            .OfType<string>()
            // Plural in some word: attendance_logs, punch_clock_settings.
            .Where(name => !name.Split('_').Any(word => word.EndsWith('s')))
            .ToList();

        singular.Should().BeEmpty("a table holds many rows, and its name says so");
    }
}
