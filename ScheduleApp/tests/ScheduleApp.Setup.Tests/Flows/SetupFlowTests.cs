using AwesomeAssertions;
using Tinapayan.Shared.Setup;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup.Tests.Flows;

/// <summary>
/// SetupFlow: what setup asks on a PC, from what's installed there, and what's chosen in the end (docs/adr/0026):
/// a workstation finds its server and trusts it, the server's PC is asked the postgres password only where someone else
/// installed PostgreSQL, an update asks nothing, a run for IT takes its answers from the command line.
/// </summary>
public class SetupFlowTests
{
    private static readonly ServerCheck Office = new("https://office-pc:5294", "OFFICE-PC", "1.0.40", "AA:BB:CC", null);

    private static readonly SetupAnswers Workstation = new() { Role = PcRole.Workstation };

    private static readonly SetupAnswers ServersPc = new() { Role = PcRole.Server };

    [Test]
    public void A_workstation_finds_the_shops_server_and_trusts_its_certificate()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);

        flow.Start.Should().Be(SetupStart.FirstInstall);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Role);
        flow.Next(Workstation).Should().Be(SetupQuestion.Server);
        var found = flow.OnlyServer([Office]);
        found.Should().Be(Office);
        flow.OnlyServer([Office, Office with { Name = "BACK-PC", Address = "https://back-pc:5294" }]).Should().BeNull("two answered: it's asked which");
        var answers = Workstation with { Server = found };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm);
        flow.Next(answers with { Confirmed = true }).Should().BeNull();

        var choices = flow.Choose(answers, new FakeHost());

        choices.ServerAddress.Should().Be("https://office-pc:5294");
        choices.ServerFingerprint.Should().Be("AA:BB:CC");
        choices.PasswordSource.Should().Be(PasswordSource.None);
    }

    [Test]
    public void A_server_that_doesnt_answer_is_taken_only_when_asked()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);
        var silent = ServerCheck.Failed("https://shop-pc:5294", "No ScheduleApp Server answered at https://shop-pc:5294.");

        flow.Next(Workstation with { Server = silent }).Should().Be(SetupQuestion.Server);
        flow.Next(Workstation with { Server = silent, InstallAnyway = true }).Should().Be(SetupQuestion.Confirm);
        flow.Choose(Workstation with { Server = silent, InstallAnyway = true }, new FakeHost())
            .Should().Match<InstallChoices>(choices => choices.ServerAddress == "https://shop-pc:5294" && choices.ServerFingerprint == null);
    }

    [Test]
    public void A_certificate_left_untrusted_is_left_for_the_app_to_ask_at_its_first_sign_in()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);

        flow.Choose(Workstation with { Server = Office, TrustCertificate = false }, new FakeHost())
            .ServerFingerprint.Should().BeNull();
    }

    [Test]
    public void A_server_of_another_version_is_noted()
    {
        var flow = new SetupFlow(Machines.Bare with { SetupVersion = "1.0.41" }, uninstall: false, ScheduleAppInstall.Shop);

        flow.VersionNote(Office).Should().Contain("older than this setup's 1.0.41");
        flow.VersionNote(Office with { Version = "1.0.41" }).Should().BeNull();
        flow.VersionNote(Office with { Version = "1.0.50" }).Should().Contain("install version 1.0.50's setup here instead");
    }

    [Test]
    public void The_server_PC_without_PostgreSQL_is_asked_nothing_and_gets_a_password_made_for_it()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);

        flow.Next(ServersPc).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(ServersPc, new FakeHost());

        choices.PasswordSource.Should().Be(PasswordSource.Generate);
        choices.PostgresPassword.Should().HaveLength(PasswordGenerator.Length);
        choices.PostgresPortTaken.Should().BeFalse();
        choices.ServerAddress.Should().Be("https://localhost:5294");
    }

    [Test]
    public void PostgreSQL_on_another_port_than_5432_or_5432_taken_where_it_would_go_stops_the_server_PCs_setup_before_it_starts()
    {
        PortProblem(Machines.Bare, ServersPc, new FakeHost { Taken = [5432] }).Should().Be(PostgresPortRules.PortTakenText);
        PortProblem(Machines.Bare, ServersPc, new FakeHost()).Should().BeNull();
        PortProblem(Machines.WithPostgres with { PostgresPort = 5433 }, ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true }, new FakeHost())
            .Should().Contain("listens on port 5433, but the app reaches it on 5432");
        PortProblem(Machines.WithPostgres with { PostgresPort = null }, ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true }, new FakeHost())
            .Should().BeNull("a port that can't be told isn't held against it");
        PortProblem(Machines.Bare, new SetupAnswers { Role = PcRole.Workstation, Server = new("https://office-pc:5294", "OFFICE-PC", "1.0.40", "AA", null) }, new FakeHost { Taken = [5432] })
            .Should().BeNull("a workstation doesn't use PostgreSQL");
        PortProblem(Machines.InstalledServer with { PostgresPort = 5433 }, new SetupAnswers(), new FakeHost(), uninstall: true)
            .Should().BeNull("an uninstall doesn't reach PostgreSQL");
    }

    private static string? PortProblem(Machine machine, SetupAnswers answers, FakeHost host, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, ScheduleAppInstall.Shop);
        var plan = InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, host), ScheduleAppInstall.Shop);
        return ServerPortRules.ProblemFor(machine, plan);
    }

    [Test]
    public void The_server_PC_with_someone_elses_PostgreSQL_is_asked_its_password_once_and_has_it_checked()
    {
        var flow = new SetupFlow(Machines.WithPostgres, uninstall: false, ScheduleAppInstall.Shop);

        flow.Next(ServersPc).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(ServersPc with { PostgresPassword = "typed" }).Should().Be(SetupQuestion.PostgresPassword, "it's checked before it's taken");
        var answers = ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm);

        var choices = flow.Choose(answers, new FakeHost());
        choices.PasswordSource.Should().Be(PasswordSource.Ask);
        choices.PostgresPassword.Should().Be("typed");
    }

    [Test]
    public void A_password_PostgreSQLs_data_left_behind_holds_is_asked_and_checked_only_once_it_is_installed_again()
    {
        var flow = new SetupFlow(Machines.Bare with { PostgresDataLeft = true }, uninstall: false, ScheduleAppInstall.Shop);

        flow.Next(ServersPc).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(ServersPc with { PostgresPassword = "old" }).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void Another_server_on_the_network_is_noted_when_this_PC_is_to_be_the_server()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);

        flow.OtherServerNote(PcRole.Server, [Office]).Should().Contain("ScheduleApp Server already answers on OFFICE-PC");
        flow.OtherServerNote(PcRole.Workstation, [Office]).Should().BeNull();
        flow.OtherServerNote(PcRole.Server, [Office with { Name = "SHOP-PC" }]).Should().BeNull("this PC is SHOP-PC");
    }

    [Test]
    public void An_update_of_the_server_PC_asks_nothing_and_keeps_its_role()
    {
        var flow = new SetupFlow(Machines.InstalledServer, uninstall: false, ScheduleAppInstall.Shop);

        flow.Start.Should().Be(SetupStart.Update);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.RoleAfter(new SetupAnswers()).Should().Be(PcRole.Server);
        flow.UpdateText.Should().Contain("updates it to 1.0.40").And.Contain("ScheduleApp Server and the shop's data");
    }

    [Test]
    public void A_newer_setup_over_its_own_older_install_updates_it_and_the_same_version_offers_changes()
    {
        new SetupFlow(Machines.InstalledServer with { SetupInstalled = true }, uninstall: false, ScheduleAppInstall.Shop).Start
            .Should().Be(SetupStart.Update, "1.0.33 is older than this setup's 1.0.40: an update, its data copied aside, never a repair");
        new SetupFlow(Machines.SetupsServer, uninstall: false, ScheduleAppInstall.Shop).Start.Should().Be(SetupStart.Change);
        new SetupFlow(Machines.InstalledServer with { InstalledVersion = "1.0.40" }, uninstall: false, ScheduleAppInstall.Shop).Start
            .Should().Be(SetupStart.Update, "no entry of setup's own: it's put back as this setup has it");
        new SetupFlow(Machines.SetupsServer with { InstalledVersion = "1.0.41" }, uninstall: false, ScheduleAppInstall.Shop).Start.Should().Be(SetupStart.Newer);
    }

    [Test]
    public void Setup_run_again_offers_what_it_can_change()
    {
        new SetupFlow(Machines.SetupsWorkstation, uninstall: false, ScheduleAppInstall.Shop).ChangeOptions
            .Should().Equal(SetupAction.AddServer, SetupAction.ChangeAddress, SetupAction.Repair, SetupAction.Uninstall);
        new SetupFlow(Machines.SetupsServer, uninstall: false, ScheduleAppInstall.Shop).ChangeOptions
            .Should().Equal(SetupAction.ChangeClockPort, SetupAction.RemoveServer, SetupAction.Repair, SetupAction.Uninstall);
        SetupFlow.Describe(SetupAction.RemoveServer).Title.Should().Be("Stop being the server's PC");
    }

    [Test]
    public void A_workstation_made_the_server_gets_PostgreSQL_with_a_made_password()
    {
        var flow = new SetupFlow(Machines.SetupsWorkstation, uninstall: false, ScheduleAppInstall.Shop);
        var answers = new SetupAnswers { Change = SetupAction.AddServer };

        flow.Next(answers).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(answers, new FakeHost());
        choices.PasswordSource.Should().Be(PasswordSource.Generate);
        choices.ServerAddress.Should().Be("https://localhost:5294");
    }

    [Test]
    public void A_workstation_pointed_at_another_server_has_it_checked_first()
    {
        var flow = new SetupFlow(Machines.SetupsWorkstation, uninstall: false, ScheduleAppInstall.Shop);
        var answers = new SetupAnswers { Change = SetupAction.ChangeAddress };

        flow.Next(answers).Should().Be(SetupQuestion.Server);
        flow.Choose(answers with { Server = Office with { Address = "https://shop-pc:5294" } }, new FakeHost())
            .ServerAddress.Should().Be("https://shop-pc:5294");
    }

    [Test]
    public void The_server_PC_given_up_points_its_app_at_the_new_server_and_never_at_itself()
    {
        var flow = new SetupFlow(Machines.SetupsServer with { ServerAddress = "https://localhost:5294" }, uninstall: false, ScheduleAppInstall.Shop);
        var answers = new SetupAnswers { Change = SetupAction.RemoveServer };

        flow.Next(answers).Should().Be(SetupQuestion.Server);
        var choices = flow.Choose(answers with { Server = Office }, new FakeHost());
        flow.RoleAfter(answers).Should().Be(PcRole.Workstation);
        choices.ServerAddress.Should().Be("https://office-pc:5294");
        choices.ServerFingerprint.Should().Be("AA:BB:CC");
    }

    [Test]
    public void An_update_keeps_the_address_and_its_fingerprint_and_another_address_keeps_neither()
    {
        var installed = Machines.InstalledWorkstation with { ServerFingerprint = "11:22" };

        new SetupFlow(installed, uninstall: false, ScheduleAppInstall.Shop).Choose(new SetupAnswers(), new FakeHost())
            .Should().Match<InstallChoices>(choices => choices.ServerAddress == "https://office-pc:5294" && choices.ServerFingerprint == "11:22");
    }

    [Test]
    public void A_newer_ScheduleApp_installed_is_left_alone()
    {
        var flow = new SetupFlow(Machines.InstalledServer with { InstalledVersion = "1.0.52" }, uninstall: false, ScheduleAppInstall.Shop);

        flow.Start.Should().Be(SetupStart.Newer);
        flow.Next(new SetupAnswers()).Should().BeNull();
        flow.NewerText.Should().Contain("1.0.52 is installed on this PC, newer than this setup's 1.0.40");
    }

    [Test]
    public void A_test_copy_of_the_server_reaches_itself_on_its_own_port()
    {
        new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.ForTest("Test")).Choose(ServersPc, new FakeHost())
            .ServerAddress.Should().Be("https://localhost:5299");
    }

    [Test]
    public void The_punch_clocks_port_is_asked_for_only_when_its_to_change_and_kept_by_an_update()
    {
        var flow = new SetupFlow(Machines.SetupsServer, uninstall: false, ScheduleAppInstall.Shop);
        var answers = new SetupAnswers { Change = SetupAction.ChangeClockPort };

        flow.Next(answers).Should().Be(SetupQuestion.ClockPort);
        flow.Next(answers with { ClockPort = 8080 }).Should().Be(SetupQuestion.Confirm);
        flow.Choose(answers with { ClockPort = 8080 }, new FakeHost()).ClockPort.Should().Be(8080);
        flow.RoleNowText.Should().Contain("no uploads from the punch clocks");

        var update = new SetupFlow(Machines.InstalledServer with { ClockPort = 8080 }, uninstall: false, ScheduleAppInstall.Shop);
        update.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        update.Choose(new SetupAnswers(), new FakeHost { Taken = [8080, 5294] }).Should()
            .Match<InstallChoices>(choices => choices.ClockPort == 8080 && choices.ServerPortTaken == null, "it's the server here that listens on both");
    }

    [Test]
    public void A_port_the_server_needs_that_something_else_holds_stops_setup_before_it_starts()
    {
        var letIn = new SetupAnswers { Change = SetupAction.ChangeClockPort, ClockPort = 8080 };
        var answers = ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true };

        PortProblem(Machines.SetupsServer, letIn, new FakeHost { Taken = [8080] }).Should().Contain("port 8080").And.Contain("push listener");
        PortProblem(Machines.SetupsServer, letIn, new FakeHost { Taken = [5294] }).Should().BeNull();
        PortProblem(Machines.SetupsServer with { ClockPort = 8080 }, letIn with { ClockPort = 0 }, new FakeHost { Taken = [5294, 8080] }).Should().BeNull();
        PortProblem(Machines.WithPostgres, answers, new FakeHost { Taken = [5432, 5294] }).Should().Contain("port 5294").And.NotContain("clocks");
        PortProblem(Machines.WithPostgres with { ServerConfigured = true, ClockPort = 8080 }, answers, new FakeHost { Taken = [5432, 8080] })
            .Should().Contain("port 8080", "the settings an uninstall left still name it");
    }

    [Test]
    [Arguments("8080", 8080)]
    [Arguments(" 0 ", 0)]
    [Arguments("70000", null)]
    [Arguments("-1", null)]
    [Arguments("5294", null)]
    [Arguments("5432", null)]
    [Arguments("clocks", null)]
    public void The_punch_clocks_port_is_a_port_of_their_own(string typed, int? port)
    {
        ServerPortRules.TryReadClockPort(typed, 5294, out var read, out var problem).Should().Be(port is not null);

        if (port is { } expected)
        {
            read.Should().Be(expected);
        }
        else
        {
            problem.Should().NotBeNull();
        }
    }

    [Test]
    public void A_run_for_IT_lets_the_punch_clocks_in_on_the_servers_PC_alone()
    {
        SetupFlow On(Machine machine) => new(machine, uninstall: false, ScheduleAppInstall.Shop);
        UnattendedRequest Asking(string? role, string port, bool repair = false) => new(false, repair, role, role == "workstation" ? "office-pc" : null, null, null, port);

        On(Machines.SetupsServer).Unattended(Asking(null, "8080"), out var letIn).Should().BeNull();
        letIn.Should().Match<SetupAnswers>(answers => answers.Change == SetupAction.ChangeClockPort && answers.ClockPort == 8080);
        On(Machines.SetupsServer).Unattended(Asking(null, "8080", repair: true), out var repaired).Should().BeNull();
        repaired.Should().Match<SetupAnswers>(answers => answers.Change == SetupAction.Repair && answers.ClockPort == 8080);
        On(Machines.Bare).Unattended(Asking("server", "8080"), out var installed).Should().BeNull();
        installed.ClockPort.Should().Be(8080);

        On(Machines.Bare).Unattended(Asking("workstation", "8080"), out _).Should().Contain("--server");
        On(Machines.SetupsServer).Unattended(Asking(null, "clocks"), out _).Should().Contain("--clock-port clocks");
    }

    [Test]
    public void The_command_line_names_the_PCs_role_its_server_and_the_clocks_port()
    {
        var server = SetupOptions.Parse(["--server", "--clock-port", "8080", "--yes"], out var problem);
        problem.Should().BeNull();
        server.Request.Should().Be(new UnattendedRequest(false, false, "server", null, null, null, "8080"));

        SetupOptions.Parse(["--workstation", "office-pc", "--fingerprint", "AA:BB"], out _).Request
            .Should().Be(new UnattendedRequest(false, false, "workstation", "office-pc", "AA:BB", null));
        SetupOptions.Parse(["--clock-port"], out problem);
        problem.Should().Contain("--clock-port takes a value");
    }

    [Test]
    public void A_run_for_IT_installs_the_server_PC_with_nothing_given_where_setup_installs_PostgreSQL()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);

        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, null), out var answers).Should().BeNull();
        answers.Role.Should().Be(PcRole.Server);
        flow.Next(answers).Should().BeNull();
    }

    [Test]
    public void A_run_for_IT_takes_a_workstations_server_and_fingerprint_and_stops_without_them()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, ScheduleAppInstall.Shop);

        flow.Unattended(new UnattendedRequest(false, false, "workstation", null, null, null), out _)
            .Should().Contain("A workstation needs ScheduleApp Server's address");
        flow.Unattended(new UnattendedRequest(false, false, "workstation", "office-pc", "AA:BB", null), out var answers).Should().BeNull();
        var choices = flow.Choose(answers, new FakeHost());
        choices.ServerAddress.Should().Be("https://office-pc:5294");
        choices.ServerFingerprint.Should().Be("AA:BB");
        flow.Unattended(new UnattendedRequest(false, false, "cashier", null, null, null), out _).Should().Contain("isn't a role");
    }

    [Test]
    public void A_run_for_IT_on_someone_elses_PostgreSQL_needs_its_password_given()
    {
        var flow = new SetupFlow(Machines.WithPostgres, uninstall: false, ScheduleAppInstall.Shop);

        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, null), out _).Should().Contain("--postgres-password");
        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, "se\"cret"), out _).Should().Contain("double quote");
        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, "secret"), out var answers).Should().BeNull();
        answers.PostgresPassword.Should().Be("secret");
    }

    [Test]
    public void A_run_for_IT_updates_asking_nothing_and_a_role_given_to_an_installed_setup_changes_it()
    {
        new SetupFlow(Machines.InstalledServer, uninstall: false, ScheduleAppInstall.Shop).Unattended(new UnattendedRequest(false, false, null, null, null, null), out var update)
            .Should().BeNull();
        new SetupFlow(Machines.InstalledServer, uninstall: false, ScheduleAppInstall.Shop).Action(update).Should().Be(SetupAction.Update);

        var installed = new SetupFlow(Machines.SetupsWorkstation, uninstall: false, ScheduleAppInstall.Shop);
        installed.Unattended(new UnattendedRequest(false, false, "server", null, null, null), out var addServer).Should().BeNull();
        installed.Action(addServer).Should().Be(SetupAction.AddServer);
        installed.Unattended(new UnattendedRequest(false, true, null, null, null, null), out var repair).Should().BeNull();
        installed.Action(repair).Should().Be(SetupAction.Repair);
    }

    [Test]
    public void A_run_for_IT_uninstalls_needing_nothing()
    {
        var flow = new SetupFlow(Machines.SetupsServer, uninstall: true, ScheduleAppInstall.Shop);

        flow.Unattended(new UnattendedRequest(true, false, null, null, null, null), out var answers).Should().BeNull();
        flow.Action(answers).Should().Be(SetupAction.Uninstall);
    }
}

/// <summary>The PCs setup's tests start from.</summary>
internal static class Machines
{
    public static Machine Bare { get; } = new() { SetupVersion = "1.0.40", ComputerName = "SHOP-PC" };

    public static Machine WithPostgres { get; } = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresPort = 5432,
    };

    public static Machine InstalledWorkstation { get; } = Bare with
    {
        DotNetRuntime = true,
        WebView2 = true,
        InstalledVersion = "1.0.33",
        ServerAddress = "https://office-pc:5294",
    };

    public static Machine InstalledServer { get; } = WithPostgres with
    {
        InstalledVersion = "1.0.33",
        HasServer = true,
        ServerConfigured = true,
        DatabaseName = "scheduleapp",
        ServerAddress = "https://localhost:5294",
    };

    /// <summary>The server's PC as this setup's own version installed it: setup run there again offers changes.</summary>
    public static Machine SetupsServer { get; } = InstalledServer with { SetupInstalled = true, InstalledVersion = Bare.SetupVersion };

    /// <summary>A workstation as this setup's own version installed it.</summary>
    public static Machine SetupsWorkstation { get; } = InstalledWorkstation with { SetupInstalled = true, InstalledVersion = Bare.SetupVersion };
}

/// <summary>This PC as setup asks it: the ports something listens on.</summary>
internal sealed class FakeHost : ISetupHost
{
    public IReadOnlyCollection<int> Taken { get; init; } = [];

    public bool IsPortFree(int port) => !Taken.Contains(port);

}
