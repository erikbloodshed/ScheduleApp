using AwesomeAssertions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Tests.Rules;

/// <summary>
/// SetupPlanRules: what a PC lacks for TinapayanCafe, with the Price API or without, what's set up in PostgreSQL, and when
/// the postgres password is asked, made or kept (docs/adr/0003).
/// </summary>
public class SetupPlanRulesTests
{
    private static readonly Machine Bare = new() { SetupVersion = "1.0.40" };

    private static readonly Machine WithPostgres = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresPort = 5432,
    };

    [Test]
    public void A_bare_PC_needs_everything_but_ASPNET_Core_unless_it_runs_the_Price_API()
    {
        SetupPlanRules.Needs(Bare, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Prerequisites
            .Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.PostgreSql);
        SetupPlanRules.Needs(Bare, SetupAction.Install, new SetupWants(Api: true, MakesSection: false)).Prerequisites
            .Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql);
    }

    [Test]
    public async Task A_kept_password_PostgreSQL_refuses_is_asked_for()
    {
        var machine = WithPostgres with { PostgresPasswordKept = true };
        var ct = TestContext.Current!.Execution.CancellationToken;

        var refused = await KeptPassword.TriedAsync(machine, "old", new Postgres(new("PostgreSQL refused that password.", Refused: true)), ct);
        var silent = await KeptPassword.TriedAsync(machine, "kept", new Postgres(new("PostgreSQL 19 didn't answer.")), ct);
        var taken = await KeptPassword.TriedAsync(machine, "kept", new Postgres(new(null)), ct);

        SetupPlanRules.Needs(refused, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password.Should().Be(PasswordSource.Ask);
        SetupPlanRules.Needs(silent, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password.Should().Be(PasswordSource.Kept, "it may be right: PostgreSQL wasn't running to say");
        SetupPlanRules.Needs(taken, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password.Should().Be(PasswordSource.Kept);
    }

    private sealed class Postgres(PostgresCheckResult result) : IPostgresPasswordCheck
    {
        public Task<PostgresCheckResult> CheckAsync(string? postgresFolder, string password, CancellationToken ct) => Task.FromResult(result);

        public Task<PostgresCheckResult> CheckOtherPcAsync(string toolsFolder, string server, AppDescription app, string database, string password, CancellationToken ct) =>
            Task.FromResult(result);
    }

    [Test]
    public void Setup_installing_PostgreSQL_makes_the_password_and_the_role()
    {
        var needs = SetupPlanRules.Needs(Bare, SetupAction.Install, new SetupWants(Api: false, MakesSection: false));

        needs.Password.Should().Be(PasswordSource.Generate);
        needs.AsksPassword.Should().BeFalse();
        SetupPlanRules.SetsUpDatabase(Bare, SetupAction.Install).Should().BeTrue();
    }

    [Test]
    public void Someone_elses_PostgreSQL_has_its_password_asked_where_a_role_is_to_be_made()
    {
        SetupPlanRules.Needs(WithPostgres, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password.Should().Be(PasswordSource.Ask);
        SetupPlanRules.Needs(WithPostgres with { RolePasswordKnown = true }, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password
            .Should().Be(PasswordSource.None, "this user is set up, and there's no Price API to set up");
        SetupPlanRules.Needs(WithPostgres with { RolePasswordKnown = true }, SetupAction.Install, new SetupWants(Api: true, MakesSection: false)).Password
            .Should().Be(PasswordSource.Ask, "the Price API's role is made as postgres");
        SetupPlanRules.Needs(WithPostgres with { RolePasswordKnown = true, ApiConfigured = true }, SetupAction.Install, new SetupWants(Api: true, MakesSection: false)).Password
            .Should().Be(PasswordSource.None);
    }

    [Test]
    public void The_apps_section_is_made_as_postgres_by_a_first_install_or_an_update_that_moves_the_app_into_the_shared_database()
    {
        var shop = InstallIdentity.Shop(TestApps.WithApi);
        var installed = WithPostgres with { RolePasswordKnown = true, InstalledVersion = "1.0.33", DatabaseName = "tinapayancafe" };

        SetupPlanRules.MakesSection(WithPostgres, SetupAction.Install, shop, "tinapayan").Should().BeTrue();
        SetupPlanRules.MakesSection(installed, SetupAction.Update, shop, "tinapayan").Should().BeTrue("it's moved out of a database of its own");
        SetupPlanRules.MakesSection(installed with { DatabaseName = "tinapayan" }, SetupAction.Update, shop, "tinapayan").Should().BeFalse("it's there");
        SetupPlanRules.MakesSection(installed with { DatabaseName = "bakeshop" }, SetupAction.Update, shop, "bakeshop").Should().BeFalse("the shop chose that one");
        SetupPlanRules.MakesSection(installed with { DatabaseName = "tinapayan", PostgresFolder = null }, SetupAction.Update, shop, "tinapayan")
            .Should().BeTrue("PostgreSQL is installed again, with nothing in it");
        foreach (var action in new[] { SetupAction.Repair, SetupAction.AddApi, SetupAction.RemoveApi, SetupAction.Uninstall })
        {
            SetupPlanRules.MakesSection(installed with { DatabaseName = "tinapayan" }, action, shop, "tinapayan").Should().BeFalse(action.ToString());
        }

        SetupPlanRules.Needs(installed, SetupAction.Update, new SetupWants(Api: false, MakesSection: true)).Password.Should().Be(PasswordSource.Ask);
        SetupPlanRules.Needs(installed with { PostgresPasswordKept = true }, SetupAction.Update, new SetupWants(Api: false, MakesSection: true)).Password
            .Should().Be(PasswordSource.Kept);
    }

    [Test]
    public void A_kept_password_is_used_rather_than_asked()
    {
        SetupPlanRules.Needs(WithPostgres with { PostgresPasswordKept = true }, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password
            .Should().Be(PasswordSource.Kept);
        SetupPlanRules.Needs(Bare with { PostgresPasswordKept = true }, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password
            .Should().Be(PasswordSource.Kept, "PostgreSQL installed again takes the one kept");
    }

    [Test]
    public void PostgreSQL_uninstalled_with_its_data_left_has_the_old_password_asked_unchecked()
    {
        SetupPlanRules.Needs(Bare with { PostgresDataLeft = true }, SetupAction.Install, new SetupWants(Api: false, MakesSection: false)).Password
            .Should().Be(PasswordSource.AskUnchecked);
    }

    [Test]
    public void An_update_by_a_user_with_no_password_for_the_role_leaves_it_alone_and_asks_nothing()
    {
        var installed = WithPostgres with { InstalledVersion = "1.0.33" };

        SetupPlanRules.SetsUpDatabase(installed, SetupAction.Update).Should().BeFalse();
        SetupPlanRules.Needs(installed, SetupAction.Update, new SetupWants(Api: false, MakesSection: false)).Password.Should().Be(PasswordSource.None);
        SetupPlanRules.SetsUpDatabase(Bare with { InstalledVersion = "1.0.33" }, SetupAction.Update)
            .Should().BeTrue("PostgreSQL is installed again, with no role in it");
    }

    [Test]
    public void A_repair_taking_the_Price_API_off_or_an_uninstall_never_needs_the_postgres_password()
    {
        foreach (var action in new[] { SetupAction.Repair, SetupAction.RemoveApi, SetupAction.Uninstall })
        {
            SetupPlanRules.Needs(WithPostgres, action, new SetupWants(Api: true, MakesSection: false)).Password.Should().Be(PasswordSource.None, action.ToString());
        }
    }

    [Test]
    public void Prerequisites_are_installed_by_an_install_an_update_or_the_Price_API_added_never_by_a_repair_or_an_uninstall()
    {
        var needs = SetupPlanRules.Needs(Bare, SetupAction.Install, new SetupWants(Api: true, MakesSection: false));

        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Install, SetupPackages.PostgreSql).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Update, SetupPackages.DotNetRuntime).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.AddApi, SetupPackages.AspNetCoreRuntime).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Repair, SetupPackages.WebView2).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Uninstall, SetupPackages.WebView2).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(SetupPlanRules.Needs(WithPostgres, SetupAction.Install, new SetupWants(Api: true, MakesSection: false)), SetupAction.Install, SetupPackages.PostgreSql)
            .Should().BeFalse("it's there");
    }

    [Test]
    public void The_Price_API_after_an_action_is_the_one_chosen_added_taken_off_or_kept()
    {
        var withApi = WithPostgres with { HasApi = true };

        SetupPlanRules.ApiAfter(Bare, SetupAction.Install, chosen: true).Should().BeTrue();
        SetupPlanRules.ApiAfter(withApi, SetupAction.RemoveApi, chosen: true).Should().BeFalse();
        SetupPlanRules.ApiAfter(WithPostgres, SetupAction.AddApi, chosen: false).Should().BeTrue();
        SetupPlanRules.ApiAfter(withApi, SetupAction.Update, chosen: false).Should().BeTrue();
        SetupPlanRules.ApiAfter(withApi, SetupAction.Repair, chosen: false).Should().BeTrue();
    }

    [Test]
    [Arguments("tinapayancafe", null)]
    [Arguments("shop_2026", null)]
    [Arguments("", "Type the database's name.")]
    [Arguments("Shop", "lower-case letters")]
    [Arguments("2026_shop", "doesn't start with a digit")]
    [Arguments("shop-pc", "lower-case letters")]
    [Arguments("template1", "PostgreSQL's own")]
    [Arguments("shop_restoring", "backups keep")]
    [Arguments("shop_replaced", "backups keep")]
    [Arguments("shop_proving", "backups keep")]
    [Arguments("tinapayancafe_test_shop", "tests' databases")]
    [Arguments("tinapayancafe_bench_shop", "tests' databases")]
    public void A_database_name_is_one_the_app_could_have_made(string name, string? problem)
    {
        if (problem is null)
        {
            SetupPlanRules.DatabaseNameProblem(TestApps.WithApi, name).Should().BeNull();
        }
        else
        {
            SetupPlanRules.DatabaseNameProblem(TestApps.WithApi, name).Should().Contain(problem);
        }
    }

    [Test]
    public void A_database_name_is_at_most_49_letters_as_the_app_leaves_room_for_a_restores_scratch_copy()
    {
        SetupPlanRules.DatabaseNameProblem(TestApps.WithApi, new string('a', 49)).Should().BeNull();
        SetupPlanRules.DatabaseNameProblem(TestApps.WithApi, new string('a', 50)).Should().Contain("at most 49");
    }

    [Test]
    [Arguments("tinapayancafe_setup_20261211_143005", true)]
    [Arguments("TINAPAYANRMS_SETUP_20261211_143005", true)]
    [Arguments("tinapayancafe", false)]
    [Arguments("tinapayancafe_setup", false)]
    [Arguments("tinapayancafe_setup_20261211x143005", false)]
    [Arguments("tinapayancafe_setup_2026121a_143005", false)]
    [Arguments("_setup_20261211_143005", true)]
    public void Setups_copy_is_told_apart_by_its_name(string name, bool isCopy)
    {
        SetupPlanRules.IsSetupCopy(name).Should().Be(isCopy);
    }
}
