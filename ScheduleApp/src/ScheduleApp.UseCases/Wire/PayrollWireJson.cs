using System.Text.Json;
using System.Text.Json.Serialization;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.UseCases.Payroll;

namespace ScheduleApp.UseCases.Wire;

/// <summary>The pay, the entered lines and the payroll groups, as they cross the wire (<see cref="WireJson"/>).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(PayrollRequest))]
[JsonSerializable(typeof(IReadOnlyList<PayrollResult>))]
[JsonSerializable(typeof(Payslip))]
[JsonSerializable(typeof(PayrollLineRequest))]
[JsonSerializable(typeof(UndertimeRequest))]
[JsonSerializable(typeof(IReadOnlyList<PayrollGroup>))]
[JsonSerializable(typeof(PayrollGroupRequest))]
[JsonSerializable(typeof(PayrollGroupMembers))]
public sealed partial class PayrollWireJson : JsonSerializerContext;
