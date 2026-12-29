using Tinapayan.Shared.Windows;

namespace ScheduleApp.Maui.WinUI;

/// <summary>The WinUI application Windows starts, which builds the MAUI app, unless it's open already.</summary>
public partial class App : MauiWinUIApplication
{
    public App()
    {
        AppStartAndEnd.ClaimOrEnd("ScheduleApp", MauiProgram.CopyKey);
        InitializeComponent();
        AppStartAndEnd.LogWhatEndsIt(this);
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
