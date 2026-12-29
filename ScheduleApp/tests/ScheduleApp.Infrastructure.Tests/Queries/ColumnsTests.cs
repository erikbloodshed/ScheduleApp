using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ScheduleApp.Infrastructure.Queries;

namespace ScheduleApp.Infrastructure.Tests.Queries;

/// <summary>
/// A Dapper read fills only the columns it selects, so a property missing from Columns would read back as its
/// default without any error. These keep the lists in step with EF's model. No database: the model is built
/// from the configurations alone.
/// </summary>
public class ColumnsTests
{
    private static readonly IModel Model = CreateModel();

    private static IModel CreateModel()
    {
        using var dbContext = new ScheduleAppDbContext(
            ScheduleAppDbContext.CreateOptions("Host=unused"));
        return dbContext.GetService<IDesignTimeModel>().Model;
    }

    [Test]
    public void Each_column_list_is_exactly_its_entitys_columns_with_id_first()
    {
        using var scope = new AssertionScope();
        foreach (var entityType in Columns.ByEntity.Keys.Select(type => Model.FindEntityType(type)!))
        {
            var table = StoreObjectIdentifier.Table(entityType.GetTableName()!, entityType.GetSchema());
            var columns = Columns.ByEntity[entityType.ClrType];

            columns.Should().BeEquivalentTo(
                entityType.GetProperties().Select(p => p.GetColumnName(table)), $"Columns lists {entityType.ClrType.Name}'s columns");
            columns[0].Should().Be("id", "every list starts with it");
        }
    }
}
