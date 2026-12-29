using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Presentation.Settings;

/// <summary>
/// What's typed on a page of Settings until its Save, the one at the page's foot (SettingsSaveBar): nobody leaves the page
/// with changes unsaved without being asked (SettingsSections).
/// </summary>
public interface ISettingsForm
{
    /// <summary>Whether the page holds anything Save would write.</summary>
    bool HasUnsavedChanges { get; }

    /// <summary>Writes everything changed on the page.</summary>
    ScreenCommand SaveCommand { get; }

    /// <summary>Puts everything on the page back as last saved.</summary>
    ScreenCommand DiscardCommand { get; }
}
