using System.Globalization;
using System.Reflection;
using Microsoft.Data.SqlClient;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure;

namespace ScheduleApp.Import;

/// <summary>
/// The earlier ScheduleApp's SQL Server database, only ever read: every statement here is a SELECT. Its tables have the names
/// and columns the rows have here. One from before a table or a column was added has what a new row starts with instead.
/// </summary>
internal sealed class EarlierDatabase(SqlConnection connection)
{
    /// <summary>The stamps it kept in UTC; every other time in it is the shop's own.</summary>
    private static readonly HashSet<string> UtcStamps = [nameof(AttendanceLog.ImportedAt), nameof(ManualAttendanceLog.CreatedAt), nameof(DayPunchPairing.EditedAt)];

    public static async Task<EarlierDatabase> OpenAsync(string connectionString)
    {
        var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString)
        {
            ApplicationIntent = ApplicationIntent.ReadOnly, ApplicationName = "ScheduleApp Import",
        }.ConnectionString);
        await connection.OpenAsync();
        return new(connection);
    }

    // The slots and windows before their owners: a day or a pairing saved meanwhile is then one without them, never the reverse.
    public async Task<AppData> ReadAsync() => new()
    {
        FlexibleSegments = await ReadAsync<FlexibleSegment>("FlexibleSegments"),
        PairingSlots = await ReadAsync<DayPunchPairingSlot>("DayPunchPairingSlots"),
        Pairings = await ReadAsync<DayPunchPairing>("DayPunchPairings"),
        ScheduleEntries = await ReadAsync<ScheduleEntry>("ScheduleEntries"),
        PayrollGroupEmployees = await ReadAsync<PayrollRunEmployee>("PayrollRunEmployees"),
        PayrollGroups = await ReadAsync<PayrollRun>("PayrollRuns"),
        PayrollLines = await ReadAsync<PayrollAdjustment>("PayrollAdjustments"),
        UndertimeWaivers = await ReadAsync<PayrollUndertimeWaiver>("PayrollUndertimeWaivers"),
        Punches = await ReadAsync<AttendanceLog>("AttendanceLogs"),
        ManualEntries = await ReadAsync<ManualAttendanceLog>("ManualAttendanceLogs"),
        Holidays = await ReadAsync<Holiday>("Holidays"),
        Employees = await ReadAsync<Employee>("Employees"),
        Departments = await ReadAsync<Department>("Departments"),
    };

    /// <summary>Its sign-ins, each an administrator here: every one could do everything there. Their passwords stay as they are.</summary>
    public async Task<IReadOnlyList<User>> ReadUsersAsync()
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Username, PasswordHash, PasswordSalt, IsActive FROM UserAccounts ORDER BY Id";
        await using var reader = await command.ExecuteReaderAsync();
        List<User> users = [];
        while (await reader.ReadAsync())
        {
            users.Add(new()
            {
                UserName = reader.GetString(0),
                FullName = reader.GetString(0),
                PasswordHash = Convert.FromBase64String(reader.GetString(1)),
                PasswordSalt = Convert.FromBase64String(reader.GetString(2)),
                PasswordIterations = EarlierPasswordIterations,
                IsActive = reader.GetBoolean(3),
                IsAdministrator = true,
            });
        }

        return users;
    }

    private const int EarlierPasswordIterations = 210_000;

    private async Task<IReadOnlyList<T>> ReadAsync<T>(string table)
        where T : class, new()
    {
        var types = await ColumnTypesAsync(table);
        List<PropertyInfo> columns = [.. Columns.Of(typeof(T)).Where(p => types.ContainsKey(p.Name))];
        List<T> rows = [];
        if (columns.Count == 0)
        {
            return rows;
        }

        // A float, as it kept hours in, comes as the decimal it stands for.
        var list = string.Join(", ", columns.Select(p => types[p.Name] == "float" ? $"CAST(ROUND([{p.Name}], {ScheduleAppDbContext.DecimalScale}) AS decimal(18, {ScheduleAppDbContext.DecimalScale}))" : $"[{p.Name}]"));
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {list} FROM [{table}] ORDER BY Id";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new T();
            for (var i = 0; i < columns.Count; i++)
            {
                columns[i].SetValue(row, reader.IsDBNull(i) ? null : ValueOf(reader, i, columns[i]));
            }

            rows.Add(row);
        }

        return rows;
    }

    private async Task<Dictionary<string, string>> ColumnTypesAsync(string table)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = @table";
        command.Parameters.AddWithValue("@table", table);
        await using var reader = await command.ExecuteReaderAsync();
        Dictionary<string, string> types = [];
        while (await reader.ReadAsync())
        {
            types.Add(reader.GetString(0), reader.GetString(1));
        }

        return types;
    }

    private static object ValueOf(SqlDataReader reader, int column, PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(DateOnly))
        {
            return reader.GetFieldValue<DateOnly>(column);
        }

        if (type == typeof(TimeOnly))
        {
            return reader.GetFieldValue<TimeOnly>(column);
        }

        if (type == typeof(DateTime))
        {
            var time = reader.GetDateTime(column);
            var local = UtcStamps.Contains(property.Name) ? DateTime.SpecifyKind(DateTime.SpecifyKind(time, DateTimeKind.Utc).ToLocalTime(), DateTimeKind.Unspecified) : time;
            return ScheduleAppDbContext.ToStoredPrecision(local);
        }

        var value = reader.GetValue(column);
        return !type.IsEnum ? value
            : value is string name ? Enum.Parse(type, name)
            : Enum.ToObject(type, Convert.ToInt32(value, CultureInfo.InvariantCulture)) is var number && Enum.IsDefined(type, number) ? number
            : throw new InvalidOperationException($"{property.DeclaringType!.Name} has a {property.Name} of {value}, which ScheduleApp doesn't know.");
    }
}
