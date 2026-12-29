using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;

namespace Tinapayan.Shared.Components.Tests.Settings;

/// <summary>
/// SettingsSections: whether the Settings dialog is open and on which page, and the screens told once it has closed, so they
/// read again what Settings changed.
/// </summary>
public class SettingsSectionsTests
{
    private readonly SignedIn _signedIn = new();

    private SettingsSections NewSections() =>
        new(TestPages.All, new ServiceCollection().AddSingleton(_signedIn).BuildServiceProvider(), new Confirmations(), new Notices());

    [Test]
    public void Its_pages_are_by_group_and_only_those_for_whoever_is_signed_in()
    {
        var sections = NewSections();
        sections.Pages.Should().Equal(TestPages.Rates, TestPages.Units, TestPages.Reset);

        _signedIn.IsAdministrator = true;

        sections.Pages.Should().Equal(TestPages.Rates, TestPages.Units, TestPages.Users, TestPages.Reset);
    }

    [Test]
    public async Task Opened_with_no_page_named_it_shows_the_first_and_open_it_stays_where_it_is()
    {
        var sections = NewSections();
        var changes = 0;
        sections.Changed += () => changes++;

        sections.Open();
        sections.Showing.Should().Be(TestPages.Rates);

        await sections.OpenAsync(TestPages.Units);
        sections.Open();

        sections.Showing.Should().Be(TestPages.Units, "the gear or :settings again doesn't take it back to the first page");
        changes.Should().Be(2);
    }

    [Test]
    public async Task Each_screen_following_it_is_told_once_it_has_closed_until_it_lets_go()
    {
        var sections = NewSections();
        var (reports, products) = (0, 0);
        using var reportsFollow = sections.OnClosed(() => { reports++; return Task.CompletedTask; });
        var productsFollow = sections.OnClosed(() => { products++; return Task.CompletedTask; });

        sections.Open();
        sections.Close();
        await sections.TellClosedAsync();
        productsFollow.Dispose();
        sections.Open();
        sections.Close();
        await sections.TellClosedAsync();

        (reports, products).Should().Be((2, 1));
    }

    // A move to another screen closes it, and the screen it moved to has just loaded: no second load for the same closing.
    [Test]
    public async Task The_screen_a_move_opened_isnt_told_of_the_closing_the_move_made()
    {
        var sections = NewSections();
        var (left, arrived) = (0, 0);
        using var leftFollow = sections.OnClosed(() => { left++; return Task.CompletedTask; });
        sections.Open();
        using var arrivedFollow = sections.OnClosed(() => { arrived++; return Task.CompletedTask; });

        sections.Close(movedOn: true);
        await sections.TellClosedAsync();

        (left, arrived).Should().Be((1, 0));

        sections.Open();
        sections.Close();
        await sections.TellClosedAsync();

        arrived.Should().Be(1, "the next closing is one it hasn't loaded since");
    }

    [Test]
    public async Task A_screen_shown_while_it_was_open_is_told_when_its_closed_where_it_stands()
    {
        var sections = NewSections();
        var told = 0;
        sections.Open();
        using var follow = sections.OnClosed(() => { told++; return Task.CompletedTask; });

        sections.Close();
        await sections.TellClosedAsync();

        told.Should().Be(1, "closed by its ✕, Settings may have changed what the screen showed as it loaded");
    }
}
