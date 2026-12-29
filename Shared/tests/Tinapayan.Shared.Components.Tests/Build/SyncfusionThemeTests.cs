using AwesomeAssertions;
using Tinapayan.Shared.Build;

namespace Tinapayan.Shared.Components.Tests.Build;

/// <summary>
/// Which of the Syncfusion theme's rules an app's page gets (Shared/build): each one that something the app's packages name
/// could match, as it's written, in the theme's order.
/// </summary>
public class SyncfusionThemeTests
{
    [Test]
    public void A_rule_that_asks_for_a_class_nothing_names_is_left_out()
    {
        const string theme = """
            .e-grid { color: red; }
            .e-schedule { color: blue; }
            .e-grid .e-schedule-cell { color: green; }
            /* A row's. */
            .e-grid > .e-row.e-active:hover { color: black; }
            td { color: white; }
            """;

        SyncfusionTheme.Of(theme, [".e-grid{}", "add('e-row e-active')"]).Should().Be("""
            .e-grid { color: red; }
            .e-grid > .e-row.e-active:hover { color: black; }
            td { color: white; }
            """, "a stylesheet and a script name the rest, and an element's name is no class");
    }

    [Test]
    [Arguments(".e-schedule, .e-grid { }", "one of its selectors could match")]
    [Arguments(".e-grid:not(.e-schedule) { }", "it matches without the class")]
    [Arguments(".e-grid:is(.e-schedule, .e-row) { }", "another class would do")]
    [Arguments(".e-grid[class*='.e-schedule'] { }", "an attribute's value is no class")]
    [Arguments(@".e-grid.\31 0 { }", "a class written with an escape isn't checked")]
    [Arguments(".e-grid /* .e-schedule */ .e-row { }", "a comment asks for nothing")]
    public void A_rule_that_could_still_match_stays_whole(string rule, string why) =>
        SyncfusionTheme.Of(rule, ["e-grid e-row"]).Should().Be(rule, why);

    [Test]
    public void A_class_only_an_assembly_names_counts()
    {
        // "e-grid e-row" as an assembly keeps it: UTF-16, after its length, which can be a letter's byte too.
        var assembly = "\u0001a" + string.Concat("e-grid e-row".Select(letter => $"{letter}\0")) + "\u0001";

        SyncfusionTheme.Of(".e-grid .e-row { }", [assembly]).Should().NotBeEmpty();
    }

    [Test]
    [Arguments("@media (width < 9px) { .e-schedule { } }", false)]
    [Arguments("@media (width < 9px) { .e-schedule { } .e-grid { } }", true)]
    [Arguments("@supports (gap: 1px) { @media print { .e-grid { } } }", true)]
    [Arguments("@font-face { font-family: e-icons; src: url(data:font/ttf;base64,AA}{'==); }", true)]
    [Arguments("@keyframes fade { from { opacity: 0; } to { opacity: 1; } }", true)]
    [Arguments("@import url(\"other.css\");", true)]
    [Arguments("@import url(\"https://fonts.googleapis.com/css2?family=Inter\");", false)]
    public void An_at_rule_stays_unless_every_rule_in_it_is_left_out(string rule, bool stays) =>
        SyncfusionTheme.Of(rule, ["e-grid"]).Should().Be(stays ? rule : "");

    [Test]
    public void Whats_quoted_ends_no_rule()
    {
        const string theme = """
            .e-grid::before { content: "}"; }
            .e-grid::after { content: '\'}'; /* } */ }
            .e-grid { background: url(data:image/svg+xml,{"}); }
            """;

        SyncfusionTheme.Of(theme, ["e-grid"]).Should().Be(theme);
    }

    [Test]
    [Arguments(".e-grid { color: red;")]
    [Arguments(".e-grid { } }")]
    [Arguments(".e-grid { } .e-row")]
    public void A_theme_that_cant_be_read_to_its_end_fails(string theme)
    {
        var make = () => SyncfusionTheme.Of(theme, ["e-grid"]);

        make.Should().Throw<InvalidDataException>("half a theme would go unnoticed until a screen came up without its styles");
    }
}
