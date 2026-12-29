namespace Tinapayan.Shared.Components.Settings;

/// <summary>The groups every app's Settings lists its pages in, in this order (docs/adr/0013-settings-in-groups.md).</summary>
public enum SettingsGroup
{
    /// <summary>How the shop works: its rates, its printouts.</summary>
    Shop,

    /// <summary>The lists the screens pick from.</summary>
    Lists,

    /// <summary>What's one person's own.</summary>
    Personal,

    /// <summary>The shop's other apps.</summary>
    Connections,

    /// <summary>Who gets in, the data's safety, and the app itself.</summary>
    System,
}

/// <summary>Who a page's settings are for, as its heading says.</summary>
public enum SettingsReach
{
    /// <summary>Kept with the data: every PC.</summary>
    Everyone,

    /// <summary>Kept for the person signed in, on every PC.</summary>
    You,

    /// <summary>Kept for the Windows user, on this PC.</summary>
    YouOnThisPc,

    /// <summary>About the PC the app is on.</summary>
    ThisPc,
}

/// <summary>
/// A page of an app's Settings: where the list has it, and what its heading says. The app lists its own
/// (<see cref="SettingsSections"/>).
/// </summary>
/// <param name="Name">Its name, in the list and over the page.</param>
/// <param name="Group">The group it's listed in.</param>
/// <param name="Component">The component that draws it, under its heading.</param>
/// <param name="Summary">What it's for, in a sentence: Search finds the page by it. It isn't shown.</param>
/// <param name="Reach">Who it's for.</param>
public sealed record SettingsPage(string Name, SettingsGroup Group, Type Component, string Summary, SettingsReach Reach)
{
    /// <summary>What's on it, by the names the page gives them: Search finds the page by these as well as by its name.</summary>
    public IReadOnlyList<string> Holds { get; init; } = [];

    /// <summary>Whether it's there to clear the app's data, so it shows in red.</summary>
    public bool ClearsData { get; init; }

    /// <summary>Whether it's listed now, for whoever is signed in; always, unless the app says.</summary>
    public Func<IServiceProvider, bool> IsListed { get; init; } = static _ => true;

    /// <summary>
    /// What <paramref name="query"/> finds here: null when it finds nothing, the page's own name (or its summary) as an empty
    /// text, or the name of what's on it. Every word typed has to be there, in any case and any order.
    /// </summary>
    public string? Find(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Has(string text) => words.All(word => text.Contains(word, StringComparison.CurrentCultureIgnoreCase));
        if (Has(Name))
        {
            return string.Empty;
        }

        return Holds.FirstOrDefault(Has) ?? (Has($"{Name} {Summary} {string.Join(' ', Holds)}") ? string.Empty : null);
    }
}
