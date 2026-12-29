using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Queries;

/// <summary>
/// The columns of what Dapper reads, id first, for its SELECT lists (<see cref="Of{T}"/>): ColumnsTests checks them against
/// EF Core's model, so a column added to the model and not here fails.
/// </summary>
internal static class Columns
{
    internal static readonly IReadOnlyDictionary<Type, string[]> ByEntity = new Dictionary<Type, string[]>
    {
        [typeof(AttendanceLog)] = ["id", "employee_id", "timestamp", "punch_type", "source", "device_serial_number", "imported_at"],
        [typeof(ManualAttendanceLog)] = ["id", "employee_id", "timestamp", "punch_type", "reason", "entered_by", "created_at"],
    };

    public static string Of<T>(string alias) => string.Join(", ", ByEntity[typeof(T)].Select(c => $"{alias}.{c}"));
}
