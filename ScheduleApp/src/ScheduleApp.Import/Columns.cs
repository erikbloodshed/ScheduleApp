using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace ScheduleApp.Import;

/// <summary>A row's columns: the properties that hold a value, not another row.</summary>
internal static class Columns
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<PropertyInfo>> Known = new();

    public static IReadOnlyList<PropertyInfo> Of(Type row) => Known.GetOrAdd(row, static type =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && IsValue(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType))]);

    /// <summary>A row in words, the same for two rows alike: how what was read is told from what was kept.</summary>
    public static string TextOf(object row, IReadOnlySet<string> except) =>
        string.Join(" | ", Of(row.GetType()).Where(p => !except.Contains(p.Name)).Select(p => $"{p.Name}={TextOfValue(p.GetValue(row))}"));

    private static bool IsValue(Type type) =>
        type.IsEnum || type == typeof(string) || type == typeof(int) || type == typeof(bool) || type == typeof(decimal)
        || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(DateTime);

    private static string TextOfValue(object? value) => value switch
    {
        null => "none",
        // 8 and 8.0000 are one amount.
        decimal number => number.ToString("0.####", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
