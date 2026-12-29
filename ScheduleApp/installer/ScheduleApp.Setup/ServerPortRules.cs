using System.Globalization;
using Tinapayan.Shared.Setup;

namespace ScheduleApp.Setup;

/// <summary>
/// When a port on this PC stops a plan, where ScheduleApp Server is, or will be: PostgreSQL's
/// (<see cref="PostgresPortRules"/>), the server's own, and the punch clocks' (docs/adr/0018).
/// </summary>
public static class ServerPortRules
{
    /// <summary>
    /// What stops this plan before it changes anything, or null: on a PC that is or becomes the server's, a PostgreSQL 19
    /// listening on another port, 5432 taken where setup is to install it, or a port the server is to listen on that
    /// another program holds, as the service would stop as it starts. A workstation, an uninstall and a server taken off
    /// the PC use none.
    /// </summary>
    public static string? ProblemFor(Machine machine, InstallPlan plan) =>
        plan.Role != PcRole.Server || plan.Action is SetupAction.Uninstall or SetupAction.RemoveServer ? null
        : machine.PostgresInstalled && PostgresPortRules.PortProblem(machine.PostgresPort) is { } problem ? problem
        : plan.Choices.PostgresPortTaken ? PostgresPortRules.PortTakenText
        : plan.Choices.ServerPortTaken is { } taken
            ? $"Something else on this PC listens on port {taken.ToString(CultureInfo.InvariantCulture)}, which ScheduleApp Server needs{(taken == plan.Choices.ClockPort ? " for the punch clocks (the earlier ScheduleApp's push listener, perhaps)" : "")}. Stop it, then run setup again."
        : null;

    /// <summary>The punch clocks' port as it was typed, 0 for none, or why it can't be that.</summary>
    /// <param name="serverPort">ScheduleApp Server's own port, which the clocks can't share.</param>
    public static bool TryReadClockPort(string? typed, int serverPort, out int port, out string? problem)
    {
        problem = !int.TryParse(typed?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port > 65535
                ? "The punch clocks' port is a number up to 65535, or 0 for none."
            : port == serverPort ? $"Port {serverPort.ToString(CultureInfo.InvariantCulture)} is the app's own: a clock can't send there."
            : port == PostgresPortRules.Default ? $"Port {PostgresPortRules.Default.ToString(CultureInfo.InvariantCulture)} is PostgreSQL's."
            : null;
        return problem is null;
    }
}
