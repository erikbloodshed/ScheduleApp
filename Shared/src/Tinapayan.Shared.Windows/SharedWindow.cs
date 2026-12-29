using Microsoft.Maui.LifecycleEvents;
using Microsoft.Web.WebView2.Core;
using Tinapayan.Shared.Components.App;

namespace Tinapayan.Shared.Windows;

/// <summary>Gives the app the window its pages' title bar works.</summary>
public static class SharedWindow
{
    /// <summary>The window's file dialogs and its title bar for the pages (IFileDialogs, IAppWindow), and the window set up as it's made.</summary>
    public static MauiAppBuilder UseSharedWindow(this MauiAppBuilder builder)
    {
        builder.Services.AddSingleton<IFileDialogs, FileDialogs>();
        builder.Services.AddSingleton<AppWindowChrome>();
        builder.Services.AddSingleton<IAppWindow>(provider => provider.GetRequiredService<AppWindowChrome>());
        builder.Services.AddSingleton(_ => new RuntimeVersion("WebView2", WebViewVersion()));
        return builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows
            .OnWindowCreated(WindowsWindow.Configure)
            .OnPlatformMessage(WindowsWindow.OnMessage)));
    }

    // The WebView2 runtime the pages are drawn by, which Windows updates by itself.
    private static string WebViewVersion()
    {
        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or FileNotFoundException)
        {
            return "Not found";
        }
    }
}
