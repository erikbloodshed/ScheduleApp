using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using ScheduleApp.Components.Tests.Fixtures;

namespace ScheduleApp.Components.Tests.Pages.Settings;

/// <summary>Settings' About in this app: the app, then ScheduleApp Server, whose own words come over the wire (ServerAboutWireTests).</summary>
public class AboutPartsTests
{
    [Test]
    public async Task It_tells_of_the_app_and_where_it_reaches_its_server()
    {
        await using var context = AppServices.NewContext();

        List<IAboutPart> parts = [.. context.Services.GetServices<IAboutPart>()];

        parts.Select(part => part.Title).Should().Equal("ScheduleApp", "ScheduleApp Server");
        parts[1].Known.Should().Equal(new AboutFact("Address", "https://localhost:5294"));
    }
}
