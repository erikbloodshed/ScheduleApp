using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Components.Tests.App;

/// <summary>Settings' About as it's drawn: the app's own card first, named as the app, then the parts it adds; and Copy.</summary>
public class AboutAppTests
{
    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddAbout(Path.Combine("C:\\Users\\Someone\\Cafe", "view-state.json"));
        context.Services.AddSingleton(new RuntimeVersion("WebView2", "142.0"));
        context.Services.AddSingleton<IAboutPart>(new Database());
        return context;
    }

    [Test]
    public async Task It_shows_the_app_and_what_it_runs_on_then_the_parts_the_app_adds()
    {
        await using var context = NewContext();

        var about = context.Render<AboutApp>();

        await about.WaitForAssertionAsync(() => about.FindAll(".about-card").Should().HaveCount(2));
        about.FindAll(".section-header").Select(title => title.TextContent).Should().Equal(AppServices.AppName, "Database");
        var app = about.FindAll(".about-card")[0];
        app.QuerySelectorAll("dt").Select(label => label.TextContent).Should().Equal("Version", "Computer", "Windows", ".NET", "WebView2", "Folder", "Logs");
        app.TextContent.Should().Contain(Environment.Version.ToString()).And.Contain("142.0").And.Contain("C:\\Users\\Someone\\Cafe\\logs");
    }

    [Test]
    public async Task Copy_puts_all_of_it_on_the_clipboard()
    {
        await using var context = NewContext();
        var about = context.Render<AboutApp>();
        await about.WaitForAssertionAsync(() => about.FindAll(".about-card").Should().HaveCount(2));

        await about.Find("button").ClickAsync(new MouseEventArgs());

        var copied = context.JSInterop.Invocations["navigator.clipboard.writeText"].Should().ContainSingle().Which;
        copied.Arguments[0].Should().BeOfType<string>().Which.Should().Contain(AppServices.AppName).And.Contain("Name: cafe");
    }

    private sealed class Database : IAboutPart
    {
        public string Title => "Database";

        public IReadOnlyList<AboutFact> Known => [new("Name", "cafe")];
    }
}
