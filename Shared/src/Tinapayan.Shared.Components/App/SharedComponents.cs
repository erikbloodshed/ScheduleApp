using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.App;

/// <summary>Registers what the shared components need from the page's services.</summary>
public static class SharedComponents
{
    /// <summary>
    /// The app's status, one for the process (a restore replaces everything every screen holds, so the window starts again:
    /// AppStatus.Restored), and the page's hosts: its toasts, its questions, its prompts and the window's close question.
    /// </summary>
    /// <typeparam name="TVimKeys">The app's Vim keys, one for each page: their on or off, the screen on show, and what the command line runs on it.</typeparam>
    /// <param name="services">The app's services.</param>
    /// <param name="name">The app's name.</param>
    /// <param name="unsavedChanges">What Windows shows while a form with changes keeps it waiting (<see cref="AppIdentity"/>).</param>
    public static IServiceCollection AddSharedComponents<TVimKeys>(this IServiceCollection services, string name, string unsavedChanges)
        where TVimKeys : VimKeysBase
    {
        services.AddSingleton(new AppIdentity(name, unsavedChanges));
        services.AddSingleton<AppStatus>();
        services.AddScoped<Notices>();
        services.AddScoped<Confirmations>();
        services.AddScoped<Prompts>();
        services.AddScoped<UnsavedChangesGuard>();
        services.AddScoped<TVimKeys>();
        services.AddScoped<VimKeysBase>(provider => provider.GetRequiredService<TVimKeys>());
        return services;
    }

    /// <summary>The page's <typeparamref name="TReloads"/>, which tells the screen showing to load again.</summary>
    public static IServiceCollection AddScreenReloads<TReloads>(this IServiceCollection services)
        where TReloads : class, IScreenReloads
    {
        services.AddScoped<TReloads>();
        services.AddScoped<IScreenReloads>(provider => provider.GetRequiredService<TReloads>());
        return services;
    }

    /// <summary>
    /// The page's Settings dialog over the app's <paramref name="pages"/> (docs/adr/0013-settings-in-groups.md): the screens load
    /// again after it, and the window asks about its unsaved changes as it closes.
    /// </summary>
    public static IServiceCollection AddSettingsDialog(this IServiceCollection services, IReadOnlyList<SettingsPage> pages)
    {
        services.AddScoped(provider => new SettingsSections(
            pages, provider, provider.GetRequiredService<Confirmations>(), provider.GetRequiredService<Notices>()));
        services.AddScoped<ISettingsDialog>(provider => provider.GetRequiredService<SettingsSections>());
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<SettingsSections>());
        return services;
    }

    /// <summary>
    /// Settings' About (docs/adr/0011-about.md), with its card on the app itself. The app adds its others after it, each an
    /// <see cref="IAboutPart"/>, in the order they're to show.
    /// </summary>
    /// <param name="services">The app's services.</param>
    /// <param name="viewStateFile">The app's view state, in this Windows user's folder of it: its log is in logs, beside it.</param>
    public static IServiceCollection AddAbout(this IServiceCollection services, string viewStateFile)
    {
        services.AddScoped<AboutState>();
        return services.AddSingleton<IAboutPart>(provider => new AppAbout(
            provider.GetRequiredService<AppIdentity>(),
            Path.Combine(Path.GetDirectoryName(viewStateFile) ?? string.Empty, "logs"),
            provider.GetServices<RuntimeVersion>()));
    }

    /// <summary>The day's automatic backup of <typeparamref name="TBackups"/>, kept in the view state and logged to the app's log.</summary>
    public static IServiceCollection AddAutomaticBackups<TBackups>(this IServiceCollection services, AutomaticBackupWords words)
        where TBackups : class, IDailyBackups =>
        services.AddSingleton(provider => new AutomaticBackups(
            provider.GetRequiredService<TBackups>(), provider.GetRequiredService<IViewStateStore>(), new BackupsLog(provider.GetRequiredService<Serilog.ILogger>()), words));
}
