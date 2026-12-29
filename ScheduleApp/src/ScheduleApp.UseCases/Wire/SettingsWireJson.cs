using System.Text.Json;
using System.Text.Json.Serialization;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.PunchClocks;

namespace ScheduleApp.UseCases.Wire;

/// <summary>The settings every PC shares, and the punch clocks, as they cross the wire (<see cref="WireJson"/>).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(AttendancePolicy))]
[JsonSerializable(typeof(PayrollPolicy))]
[JsonSerializable(typeof(PunchClockSettings))]
[JsonSerializable(typeof(PunchClockStatus))]
[JsonSerializable(typeof(PunchClockCommand))]
[JsonSerializable(typeof(PunchClockFetch))]
public sealed partial class SettingsWireJson : JsonSerializerContext;
