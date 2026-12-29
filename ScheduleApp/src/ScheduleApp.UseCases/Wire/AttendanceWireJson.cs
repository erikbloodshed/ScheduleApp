using System.Text.Json;
using System.Text.Json.Serialization;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Attendance;

namespace ScheduleApp.UseCases.Wire;

/// <summary>The attendance, the punches and the pairings, as they cross the wire (<see cref="WireJson"/>).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(AttendanceRequest))]
[JsonSerializable(typeof(AttendanceRunResult))]
[JsonSerializable(typeof(PunchDay))]
[JsonSerializable(typeof(IReadOnlyList<AttendanceLog>))]
[JsonSerializable(typeof(ManualEntryRequest))]
[JsonSerializable(typeof(ManualEntryImportRequest))]
[JsonSerializable(typeof(PunchImportRequest))]
[JsonSerializable(typeof(ImportCount))]
[JsonSerializable(typeof(PairingSaveRequest))]
public sealed partial class AttendanceWireJson : JsonSerializerContext;
