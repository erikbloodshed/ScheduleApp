using Syncfusion.Licensing;

namespace ScheduleApp.Components.Tests.Fixtures;

/// <summary>Registers the licence key the app is built with (MauiProgram): without it a workbook has a row about the trial, and what's exported can't be read back.</summary>
public static class SyncfusionLicense
{
    [Before(Assembly)]
    public static void Register()
    {
        if (Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY")?.Trim() is { Length: > 0 } key)
        {
            SyncfusionLicenseProvider.RegisterLicense(key);
        }
    }
}
