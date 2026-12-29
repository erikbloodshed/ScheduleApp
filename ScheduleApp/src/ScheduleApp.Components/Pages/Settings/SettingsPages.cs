using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;

namespace ScheduleApp.Components.Pages.Settings;

/// <summary>
/// Settings' pages, in the groups every app's Settings has (TinapayanSystems' docs/adr/0013-settings-in-groups.md). The server's
/// own are an administrator's alone.
/// </summary>
public static class SettingsPages
{
    private static readonly Func<IServiceProvider, bool> Administrators = services => services.GetRequiredService<CurrentUserState>().IsAdministrator;

    private static readonly Func<IServiceProvider, bool> WhoeverSeesSettings =
        services => services.GetRequiredService<CurrentUserState>().CanView(AccessArea.Settings);

    public static SettingsPage Attendance { get; } = new(
        "Attendance", SettingsGroup.Shop, typeof(AttendanceSettings), "How punches are matched to a schedule, and what counts as late, short or overtime.",
        SettingsReach.Everyone)
    {
        Holds = ["Punch Windows", "Buffers", "Grace Period", "Night Differential Hours", "Break Gap", "Duplicate Punch", "Default Work Time"],
        IsListed = WhoeverSeesSettings,
    };

    public static SettingsPage Payroll { get; } = new(
        "Payroll", SettingsGroup.Shop, typeof(PayrollSettings), "What hours are worth, and the company's name on the payslips.", SettingsReach.Everyone)
    {
        Holds = ["Overtime Rate", "Night Differential Rate", "Rest Day Premium", "Holiday Premium", "Company Name", "Net Pay Rounding"],
        IsListed = WhoeverSeesSettings,
    };

    public static SettingsPage Departments { get; } = new(
        "Departments", SettingsGroup.Lists, typeof(Departments), "What the employees are listed under.", SettingsReach.Everyone);

    public static SettingsPage MyAccount { get; } = new(
        "My Account", SettingsGroup.Personal, typeof(MyAccount), "Your own password.", SettingsReach.You)
    {
        Holds = ["Change My Password"],
    };

    public static SettingsPage Keyboard { get; } = new(
        "Keyboard", SettingsGroup.Personal, typeof(Keyboard), "Work the app from the keyboard, as the Vim editor is.", SettingsReach.YouOnThisPc)
    {
        Holds = ["Vim keys"],
    };

    public static SettingsPage PunchClock { get; } = new(
        "Punch Clock", SettingsGroup.Connections, typeof(PunchClockSettingsPage), "The clock ScheduleApp Server fetches punches from.", SettingsReach.Everyone)
    {
        Holds = ["IP Address", "Port", "Comm Key", "TCP", "UDP"],
        IsListed = WhoeverSeesSettings,
    };

    public static SettingsPage ServerCertificate { get; } = new(
        "Server Certificate", SettingsGroup.Connections, typeof(ServerCertificate), "How a PC knows it has reached this ScheduleApp Server.", SettingsReach.ThisPc)
    {
        Holds = ["Fingerprint"],
        IsListed = Administrators,
    };

    public static SettingsPage Users { get; } = new(
        "Users", SettingsGroup.System, typeof(Users), "Who can sign in, and what each may see and change.", SettingsReach.Everyone)
    {
        Holds = ["New User", "Password", "Administrator", "Rights"],
        IsListed = Administrators,
    };

    public static SettingsPage SignIns { get; } = new(
        "Sign-Ins", SettingsGroup.System, typeof(SignIns), "Who is signed in now, how long a sign-in lasts, and when an idle window locks.",
        SettingsReach.Everyone)
    {
        Holds = ["Signed In", "Sign-In Hours", "Lock After", "Auto-Lock"],
        IsListed = Administrators,
    };

    public static SettingsPage Backups { get; } = new(
        "Backups", SettingsGroup.System, typeof(ServerBackups), "Copies of all of ScheduleApp's data, taken by the server and kept on its PC.", SettingsReach.Everyone)
    {
        Holds = ["Back Up Now", "Also Copy To"],
        IsListed = Administrators,
    };

    public static SettingsPage About { get; } = new(
        "About", SettingsGroup.System, typeof(AboutApp), "The app's version, and the server and database it uses.", SettingsReach.ThisPc)
    {
        Holds = ["Version", "PostgreSQL", "Server address"],
    };

    /// <summary>Every page, in the order its group lists it.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } =
    [
        Attendance, Payroll,
        Departments,
        MyAccount, Keyboard,
        PunchClock, ServerCertificate,
        Users, SignIns, Backups, About,
    ];
}
