using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tinapayan.Shared.Testing.Theme;

/// <summary>
/// The page's Syncfusion theme, syncfusion.css, as the app's build makes it of the package's (Shared/build): checked on the
/// packages at SyncfusionVersion, so an upgrade that changes how they're laid out or written fails here, not as a control
/// with no style in the window. Each app whose page links it runs these on its own.
/// </summary>
public partial class PageThemeTests
{
    private static readonly string PageTheme = Path.Combine(AppContext.BaseDirectory, "syncfusion.css");

    /// <summary>The package's theme first, then the packages' files that name their components' classes.</summary>
    private static readonly string[] MadeOf = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "syncfusion-made-of.txt"));

    [Test]
    public void The_page_has_every_rule_of_the_theme_the_apps_components_come_with()
    {
        var theirs = MadeOf.Skip(1).Where(file => file.EndsWith(".css", StringComparison.OrdinalIgnoreCase)).SelectMany(RulesIn).ToHashSet();
        theirs.IntersectWith(RulesIn(MadeOf[0]));

        theirs.Should().HaveCountGreaterThan(5000, "the packages' stylesheets, one a component, have the theme's own rules");
        theirs.Except(RulesIn(PageTheme)).Should().BeEmpty();
    }

    [Test]
    public void The_page_hasnt_the_rules_for_every_component_Syncfusion_makes() =>
        new FileInfo(PageTheme).Length.Should().BeLessThan(new FileInfo(MadeOf[0]).Length / 2,
            "a file that names every component's classes, among those the theme is made by, would keep them all: the window opens faster without");

    /// <summary>A stylesheet's style rules, those in at-rules too, spaced alike.</summary>
    private static HashSet<string> RulesIn(string stylesheet) =>
        [.. StyleRule().Matches(Comment().Replace(File.ReadAllText(stylesheet), "")).Select(rule => Spaces().Replace(rule.Value, " ").Trim())];

    [GeneratedRegex(@"[^{}]+\{[^{}]*\}")]
    private static partial Regex StyleRule();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
