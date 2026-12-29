using AwesomeAssertions;
using Microsoft.AspNetCore.Routing;
using ScheduleApp.Client;
using ScheduleApp.Server.Sessions;
using ScheduleApp.UseCases;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Tests;

/// <summary>
/// The wire's contract (docs/adr/0002, docs/adr/0013): every use case the screens can hold is implemented on the server, inside
/// UseCases and internal, and in ScheduleApp.Client over HTTPS, and answered only to an app of the server's version. Each
/// method's round trip is the wire tests' to check.
/// </summary>
public class ContractTests
{
    /// <summary>
    /// What UseCases holds that the screens never call: the request's user, which the server sets, and the live changes'
    /// two ends (docs/adr/0005), the server's feed and the app's notices.
    /// </summary>
    private static readonly HashSet<Type> NotUseCases = [typeof(ICurrentUser), typeof(UseCases.Changes.IChangeFeed), typeof(UseCases.Changes.IChangeNotices)];

    private static IEnumerable<Type> UseCaseInterfaces =>
        typeof(UseCaseRegistration).Assembly.GetExportedTypes().Where(type => type.IsInterface && !NotUseCases.Contains(type));

    [Test]
    public void Every_use_case_has_an_internal_implementation_on_the_server()
    {
        var missing = UseCaseInterfaces
            .Where(contract => !typeof(UseCaseRegistration).Assembly.GetTypes().Any(type => type is { IsClass: true, IsPublic: false } && contract.IsAssignableFrom(type)))
            .Select(contract => contract.Name);

        missing.Should().BeEmpty();
    }

    [Test]
    public void Every_use_case_has_a_client()
    {
        var missing = UseCaseInterfaces
            .Where(contract => !typeof(ClientRegistration).Assembly.GetTypes().Any(type => type.IsClass && contract.IsAssignableFrom(type)))
            .Select(contract => contract.Name);

        missing.Should().BeEmpty();
    }

    [Test]
    public async Task Every_endpoint_refuses_an_app_of_another_version_but_those_the_app_isnt_alone_in_calling()
    {
        await using var server = ServerHost.Build([], builder => builder.Configuration["ConnectionStrings:Default"] = "Host=localhost;Database=unused;Username=unused");

        var endpoints = ((IEndpointRouteBuilder)server).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToList();
        var answeringAny = endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<ForTheApp>() is null or { AlsoAnother: true })
            .Select(endpoint => endpoint.RoutePattern.RawText!);

        endpoints.Should().Contain(endpoint => endpoint.RoutePattern.RawText == "/api/v1/accounts/sign-in", "the list is the server's");
        answeringAny.Where(path => !AnsweringAny.Any(open => open.EndsWith('/') ? path.StartsWith(open, StringComparison.Ordinal) : path == open)).Should().BeEmpty();
    }

    /// <summary>
    /// What answers whoever asks, whatever their version: a check that the server is up, the live changes' line, which tells
    /// an app left open to load again, and so to learn it's refused, the sign-in, which opens a locked window for what was
    /// typed in it to be read, and the sign-out, as an app is closed to be updated. One ending in / is all that's under it.
    /// </summary>
    private static readonly string[] AnsweringAny = ["/status", "/hubs/", "/api/v1/accounts/sign-in", "/api/v1/accounts/me/sign-out"];

    [Test]
    public void No_implementation_of_a_use_case_is_public()
    {
        typeof(UseCaseRegistration).Assembly.GetExportedTypes()
            .Where(type => type.IsClass && UseCaseInterfaces.Any(contract => contract.IsAssignableFrom(type)))
            .Select(type => type.Name)
            .Should().BeEmpty("the app must not be able to run one (docs/adr/0010)");
    }
}
