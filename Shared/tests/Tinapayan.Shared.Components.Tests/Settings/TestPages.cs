using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;

namespace Tinapayan.Shared.Components.Tests.Settings;

/// <summary>An app's pages: one with a rate to save, a list, one only an administrator is shown, and one that clears data.</summary>
internal static class TestPages
{
    public static SettingsPage Rates { get; } = new("Rates", SettingsGroup.Shop, typeof(RatesPage), "What everything is priced with.", SettingsReach.Everyone)
    {
        Holds = ["VAT %", "Wastage %"],
    };

    public static SettingsPage Units { get; } = new("Units", SettingsGroup.Lists, typeof(PlainPage), "What things are measured in.", SettingsReach.Everyone);

    public static SettingsPage Users { get; } = new("Users", SettingsGroup.System, typeof(PlainPage), "Who signs in.", SettingsReach.Everyone)
    {
        IsListed = services => services.GetRequiredService<SignedIn>().IsAdministrator,
    };

    public static SettingsPage Reset { get; } = new("Reset", SettingsGroup.System, typeof(PlainPage), "Clears everything.", SettingsReach.Everyone) { ClearsData = true };

    /// <summary>Not in their groups' order, which the dialog puts them in.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } = [Users, Reset, Units, Rates];
}

internal sealed class SignedIn
{
    public bool IsAdministrator { get; set; }
}

/// <summary>A rate kept in memory, saved by the page's Save.</summary>
internal sealed class RatesState() : SettingsFormState(new Serilog.LoggerConfiguration().CreateLogger())
{
    private string _rate = "";

    public string Saved { get; set; } = "12";

    /// <summary>What Save is refused with; null when it isn't.</summary>
    public string? Refusal { get; set; }

    public string Rate
    {
        get => _rate;
        set => RaiseAndSetIfChanged(ref _rate, value);
    }

    protected override object Fields => Rate;

    protected override Task ReadAsync()
    {
        Rate = Saved;
        return Task.CompletedTask;
    }

    protected override Task WriteAsync()
    {
        if (Refusal is { } refusal)
        {
            throw new Core.Rules.BusinessRuleException(refusal);
        }

        Saved = Rate;
        return Task.CompletedTask;
    }
}

internal sealed class RatesPage : ScreenBase<RatesState>
{
    protected override ScreenCommand? LoadCommand => State?.LoadCommand;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        builder.OpenComponent<SettingsSaveBar>(0);
        builder.AddComponentParameter(1, nameof(SettingsSaveBar.Form), State);
        builder.CloseComponent();
    }
}

internal sealed class PlainPage : Microsoft.AspNetCore.Components.ComponentBase
{
    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) =>
        builder.AddMarkupContent(0, "<p class=\"plain\">A page with nothing to save.</p>");
}
