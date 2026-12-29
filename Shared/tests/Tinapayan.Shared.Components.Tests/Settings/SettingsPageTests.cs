using AwesomeAssertions;

namespace Tinapayan.Shared.Components.Tests.Settings;

/// <summary>What Settings' search finds a page by.</summary>
public class SettingsPageTests
{
    [Test]
    [Arguments("", "")]
    [Arguments("rat", "")]
    [Arguments("VAT", "VAT %")]
    [Arguments("% wast", "Wastage %")]
    [Arguments("priced", "")]
    [Arguments("rates wastage", "")]
    [Arguments("printer", null)]
    [Arguments("vat printer", null)]
    public void It_finds_a_page_by_its_name_by_whats_on_it_then_by_what_its_for(string query, string? holds) =>
        TestPages.Rates.Find(query).Should().Be(holds);
}
