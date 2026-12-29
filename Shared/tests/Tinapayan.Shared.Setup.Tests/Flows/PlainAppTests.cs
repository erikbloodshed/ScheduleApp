using AwesomeAssertions;
using Tinapayan.Shared.Setup.Terminal;

namespace Tinapayan.Shared.Setup.Tests.Flows;

/// <summary>An app with no API for the shop's others: nothing asks about one, offers one or takes a switch for one.</summary>
public class PlainAppTests
{
    private static readonly InstallIdentity Plain = InstallIdentity.Shop(TestApps.Plain);

    [Test]
    public void A_first_install_asks_the_database_then_to_go_ahead()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, Plain);
        var answers = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "bakeshop" };

        flow.Next(answers).Should().Be(SetupQuestion.Confirm);

        var plan = InstallPlanRules.For(Machines.Bare, flow.Action(answers), flow.Choose(answers, new FakeHost()), Plain);
        plan.Choices.Api.Should().BeFalse();
        plan.Steps.Select(step => step.Kind).Should().NotContain([StepKind.Service, StepKind.SetUpApi, StepKind.FirewallRules, StepKind.StartService, StepKind.CheckApi]);
        plan.Prerequisites.Select(step => step.Package).Should().NotContain(SetupPackages.AspNetCoreRuntime);
    }

    [Test]
    public void Run_again_it_lets_the_other_PCs_in_repairs_or_uninstalls_with_no_API_to_add()
    {
        new SetupFlow(Machines.SetUp, uninstall: false, Plain).ChangeOptions.Should().Equal(SetupAction.LetOtherPcsIn, SetupAction.Repair, SetupAction.Uninstall);
    }

    [Test]
    public void The_command_line_takes_the_APIs_switches_only_for_an_app_that_has_one()
    {
        SetupOptions.Parse(TestApps.WithApi, ["--price-api", "--yes"], out var problem)!.Api.Should().BeTrue();
        problem.Should().BeNull();
        SetupOptions.Parse(TestApps.WithApi, ["--no-price-api", "--yes"], out _)!.Api.Should().BeFalse();
        SetupOptions.Parse(TestApps.WithApi, ["--yes"], out _)!.Api.Should().BeNull();

        SetupOptions.Parse(TestApps.Plain, ["--price-api", "--yes"], out problem);
        problem.Should().Contain("--price-api");
        SetupOptions.UsageOf(TestApps.Plain).Should().Contain("TinapayanCafe-Setup.exe").And.NotContain("api");
        SetupOptions.UsageOf(TestApps.WithApi).Should().Contain("--no-price-api");
    }
}
