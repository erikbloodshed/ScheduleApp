using System.Text.Json;
using System.Text.Json.Serialization;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.UseCases.Wire;

/// <summary>The employees and departments, the scheduled days and the holidays, as they cross the wire (<see cref="WireJson"/>).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(IReadOnlyList<EmployeeListItem>))]
[JsonSerializable(typeof(EmployeeDetail))]
[JsonSerializable(typeof(EmployeeSaveRequest))]
[JsonSerializable(typeof(BlacklistRequest))]
[JsonSerializable(typeof(EmployeeImportRequest))]
[JsonSerializable(typeof(IReadOnlyList<DepartmentDetail>))]
[JsonSerializable(typeof(DepartmentDetail))]
[JsonSerializable(typeof(ScheduleRequest))]
[JsonSerializable(typeof(IReadOnlyList<ScheduleDay>))]
[JsonSerializable(typeof(ScheduleApplyRequest))]
[JsonSerializable(typeof(ScheduleClearRequest))]
[JsonSerializable(typeof(ScheduleImportRequest))]
[JsonSerializable(typeof(IReadOnlyList<HolidayDetail>))]
[JsonSerializable(typeof(HolidayDetail))]
public sealed partial class StaffWireJson : JsonSerializerContext;
