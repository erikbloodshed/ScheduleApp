using Microsoft.Extensions.Configuration;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Import;

/// <summary>
/// The earlier app's settings: the figures its attendance and payroll went by, its punch clock, and its database. As it did, the
/// PC's shared file, where its Settings screen saved, is laid over the appsettings.json beside the app.
/// </summary>
internal sealed class EarlierSettings(string path, string sharedPath)
{
    /// <summary>Where the earlier app kept the settings changed on this PC.</summary>
    public static string SharedOnThisPc { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ScheduleApp", "shared.appsettings.json");

    private readonly IConfigurationRoot _file = new ConfigurationBuilder()
        .AddJsonFile(File.Exists(path) ? Path.GetFullPath(path) : throw new BusinessRuleException($"There's no file {path}."))
        .AddJsonFile(Path.GetFullPath(sharedPath), optional: true)
        .Build();

    public string? ConnectionString => _file.GetConnectionString("ScheduleDb");

    /// <summary>What the file has; what it leaves out is as a new ScheduleApp starts with.</summary>
    public AppSettings Read()
    {
        var attendance = new AttendancePolicy();
        _file.GetSection("Attendance:Policy").Bind(attendance);
        attendance.DefaultWorkTimeHours = _file.GetValue("Attendance:DefaultWorkTimeHours", attendance.DefaultWorkTimeHours);
        SettingsRules.Normalize(attendance);

        var payroll = new PayrollPolicy();
        _file.GetSection("Payroll:Policy").Bind(payroll);
        payroll.CompanyName = _file["Payroll:CompanyName"] ?? string.Empty;
        SettingsRules.Normalize(payroll);

        var clock = new PunchClockSettings
        {
            Address = _file["Attendance:DeviceIp"] ?? string.Empty,
            Port = _file.GetValue("Attendance:DevicePort", PunchClockSettings.DefaultPort),
            CommKey = _file.GetValue("Attendance:DeviceCommKey", 0),
            Transport = _file.GetValue("Attendance:DeviceTransport", PunchClockTransport.Tcp),
        };
        SettingsRules.Normalize(clock);
        return new(attendance, payroll, clock);
    }
}
