using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Syncfusion.Blazor;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Testing.Components;

namespace Tinapayan.Shared.Components.Tests.Fixtures;

/// <summary>
/// What the shared components are given by an app and its page, in a bUnit context: their own registrations
/// (SharedComponents.AddSharedComponents), the window (<see cref="FakeAppWindow"/>), Vim keys with no commands of an app's, and a
/// Settings dialog that says when it's closed.
/// </summary>
public static class AppServices
{
    public const string AppName = "Test App";

    public const string UnsavedChanges = "A record has changes you haven't saved.";

    public static BunitContext NewContext()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSyncfusionBlazor();
        context.Services.AddSharedComponents<TestVimKeys>(AppName, UnsavedChanges);
        context.Services.AddSingleton(Log.Logger);
        context.Services.AddScoped<TestSettings>();
        context.Services.AddScoped<ISettingsDialog>(provider => provider.GetRequiredService<TestSettings>());
        context.Services.AddSingleton<FakeAppWindow>();
        context.Services.AddSingleton<IAppWindow>(provider => provider.GetRequiredService<FakeAppWindow>());
        return context;
    }

    /// <summary>
    /// Renders as the app's BlazorWebView does, interactively, for a test that draws a Syncfusion dialog: the dialog asks,
    /// to tell a static page from an interactive one. Once the test's services are all added, since asking for the
    /// renderer builds them, and none can be added after.
    /// </summary>
    public static BunitContext RenderingAsTheWebView(this BunitContext context)
    {
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("WebView", isInteractive: true));
        return context;
    }
}

/// <summary>Vim keys that are off, with no commands.</summary>
public sealed class TestVimKeys() : VimKeysBase(() => false, new VimCommandLine([]))
{
    protected override VimCommandResult OpenSettings() => new("No Settings here.");
}

/// <summary>A Settings dialog the test closes.</summary>
public sealed class TestSettings : ISettingsDialog
{
    private readonly List<Func<Task>> _loads = [];

    public event Action? Changed;

    public bool IsOpen { get; private set; }

    public void Open()
    {
        IsOpen = true;
        Changed?.Invoke();
    }

    public IDisposable OnClosed(Func<Task> load)
    {
        _loads.Add(load);
        return System.Reactive.Disposables.Disposable.Create(() => _loads.Remove(load));
    }

    public Task CloseAsync()
    {
        IsOpen = false;
        Changed?.Invoke();
        return Task.WhenAll(_loads.Select(load => load()));
    }
}
