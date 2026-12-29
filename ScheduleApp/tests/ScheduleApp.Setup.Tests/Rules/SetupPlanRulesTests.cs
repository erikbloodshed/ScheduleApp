using AwesomeAssertions;
using Tinapayan.Shared.Setup;

namespace ScheduleApp.Setup.Tests.Rules;

/// <summary>
/// SetupPlanRules: what a PC lacks for its role, and when the postgres password is asked, made or kept (docs/adr/0026).
/// </summary>
public class SetupPlanRulesTests
{
    private static readonly Machine Bare = new() { SetupVersion = "1.0.40", ComputerName = "OFFICE-PC" };

    private static readonly Machine WithPostgres = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresPort = 5432,
    };

    [Test]
    public void A_workstation_is_never_asked_and_gets_no_server_prerequisites()
    {
        var needs = SetupPlanRules.Needs(Bare, PcRole.Workstation);

        needs.Password.Should().Be(PasswordSource.None);
        needs.Prerequisites.Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime);
    }

    [Test]
    public void A_server_without_PostgreSQL_gets_it_with_a_made_password_and_nothing_asked()
    {
        var needs = SetupPlanRules.Needs(Bare, PcRole.Server);

        needs.Password.Should().Be(PasswordSource.Generate);
        needs.AsksPassword.Should().BeFalse();
        needs.SetupServerAgain.Should().BeFalse();
        needs.Prerequisites.Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql);
    }

    [Test]
    public void A_server_set_up_already_is_never_asked()
    {
        var needs = SetupPlanRules.Needs(WithPostgres with { ServerConfigured = true }, PcRole.Server);

        needs.Password.Should().Be(PasswordSource.None);
        needs.Prerequisites.Should().BeEmpty();
    }

    [Test]
    public void A_server_whose_password_setup_kept_is_never_asked()
    {
        SetupPlanRules.Needs(WithPostgres with { PostgresPasswordKept = true }, PcRole.Server).Password.Should().Be(PasswordSource.Kept);
    }

    [Test]
    public void A_server_whose_PostgreSQL_someone_else_installed_is_asked_once()
    {
        var needs = SetupPlanRules.Needs(WithPostgres, PcRole.Server);

        needs.Password.Should().Be(PasswordSource.Ask);
        needs.AsksPassword.Should().BeTrue();
    }

    [Test]
    public void A_server_set_up_once_whose_PostgreSQL_is_gone_gets_it_again_and_is_set_up_again()
    {
        var needs = SetupPlanRules.Needs(Bare with { ServerConfigured = true, PostgresPasswordKept = true }, PcRole.Server);

        needs.PostgreSql.Should().BeTrue();
        needs.Password.Should().Be(PasswordSource.Kept);
        needs.SetupServerAgain.Should().BeTrue();
    }

    [Test]
    public void A_server_whose_PostgreSQL_left_its_data_is_asked_the_old_password()
    {
        SetupPlanRules.Needs(Bare with { PostgresDataLeft = true }, PcRole.Server).Password.Should().Be(PasswordSource.AskUnchecked);
    }

    [Test]
    public void Only_an_install_an_update_or_adding_the_server_installs_prerequisites()
    {
        var needs = SetupPlanRules.Needs(Bare, PcRole.Server);

        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.AddServer, SetupPackages.PostgreSql).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Repair, SetupPackages.DotNetRuntime).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Uninstall, SetupPackages.WebView2).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(SetupPlanRules.Needs(WithPostgres, PcRole.Server), SetupAction.Install, SetupPackages.PostgreSql).Should().BeFalse();
    }

}
