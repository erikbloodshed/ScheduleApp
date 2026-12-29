using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using Tinapayan.Shared.Testing.Screens;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Components.Tests.Fixtures;

/// <summary>
/// The app's own registrations (ServiceRegistration.AddScheduleApp) in a bUnit context, which stands in for what the
/// web view and the MAUI app give a page: navigation, JavaScript, the window (<see cref="FakeAppWindow"/>) and its file
/// dialogs (<see cref="FakeFileDialogs"/>). Nothing here opens a connection; the connection string only has to be one.
/// </summary>
public static class AppServices
{
    public static BunitContext NewContext()
    {

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:Address"] = "https://localhost:5294" })
            .Build();
        context.Services.AddSyncfusionBlazor();
        // A file that's never read or written: the store below takes its place.
        context.Services.AddScheduleApp(configuration, Path.Combine(Path.GetTempPath(), "scheduleapp-components-tests", "view-state.json"));

        // The Windows user's view state is a file in their app data folder: the tests keep theirs in memory.
        context.Services.AddSingleton<IViewStateStore>(new InMemoryViewStateStore());

        // An administrator signed in, so every screen shows; a test of rights signs in someone else (SignedInAs).
        context.Services.AddSingleton(SignedIn(Administrator));
        context.Services.AddSingleton<FakeAppWindow>();
        context.Services.AddSingleton<IAppWindow>(provider => provider.GetRequiredService<FakeAppWindow>());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        return context;
    }

    /// <summary>
    /// Renders as the app's BlazorWebView does, interactively, for a test that draws a Syncfusion dialog: the dialog asks,
    /// to tell a static page from an interactive one. Once the test's services are all added, since asking for the
    /// renderer builds them, and none can be added after.
    /// </summary>
    public static readonly SignedInUser Administrator = new(1, "admin", "Admin (test)", true, []);

    /// <summary>Signs <paramref name="user"/> in, in place of the administrator the context starts with.</summary>
    public static BunitContext SignedInAs(this BunitContext context, SignedInUser user)
    {
        context.Services.GetRequiredService<CurrentUserState>().Set(user);
        return context;
    }

    private static CurrentUserState SignedIn(SignedInUser user)
    {
        var current = new CurrentUserState();
        current.Set(user);
        return current;
    }

    public static BunitContext RenderingAsTheWebView(this BunitContext context)
    {
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("WebView", isInteractive: true));
        return context;
    }
}
