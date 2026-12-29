using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A number box with the cursor, not typed into, shown a number the screen worked out meanwhile (tinapayan.showUntyped,
/// which NumberField calls): a section picked on a line, its grams filled in, the cursor already in Grams by Tab. It shows,
/// selected, so typing replaces it; but never over a key typed that the server hadn't heard of yet, nor in a box the
/// cursor has left (2026-12-02).
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class UntypedNumberTests(EdgeBrowser edge)
{
    private const string Markup =
        """
        <input id="pick" type="text" value="Dough (section)">
        <span class="number-field"><input id="grams" type="text" value=""></span>
        """;

    private static Task<bool> ShowAsync(ScriptPage page, string drawn, string number) =>
        page.EvaluateAsync<bool>(
            "([drawn, number]) => window.tinapayan.showUntyped(document.getElementById('grams'), drawn, number)",
            new[] { drawn, number });

    [Test]
    public async Task A_box_with_the_cursor_not_typed_into_shows_the_number_selected_and_typing_replaces_it()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.Page.FocusAsync("#pick");
        await page.Keyboard.PressAsync("Tab");

        (await ShowAsync(page, "", "1,855.0")).Should().BeTrue();

        (await page.ValueOfAsync("#grams")).Should().Be("1,855.0");
        await page.Keyboard.TypeAsync("300");
        (await page.ValueOfAsync("#grams")).Should().Be("300", "the number was selected, so the keys replaced it");
    }

    [Test]
    public async Task A_key_typed_before_the_number_came_is_kept()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.Page.FocusAsync("#grams");
        await page.Keyboard.TypeAsync("5");

        (await ShowAsync(page, "", "1,855.0")).Should().BeFalse();

        (await page.ValueOfAsync("#grams")).Should().Be("5");
    }

    [Test]
    public async Task A_box_the_cursor_has_left_is_left_to_the_next_drawing()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.Page.FocusAsync("#pick");

        (await ShowAsync(page, "", "1,855.0")).Should().BeFalse();

        (await page.ValueOfAsync("#grams")).Should().BeEmpty();
    }

    // A text box (TextField) is gone on from, not replaced: its new text isn't selected.
    [Test]
    public async Task A_text_box_shows_its_text_with_the_cursor_after_it()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.Page.FocusAsync("#pick");

        (await page.EvaluateAsync<bool>("window.tinapayan.showUntyped(document.getElementById('pick'), 'Dough (section)', 'BRD-0002', false)")).Should().BeTrue();

        await page.Keyboard.TypeAsync("5");
        (await page.ValueOfAsync("#pick")).Should().Be("BRD-00025");
    }

    // Its own text comes back from a box of several lines with \n, where an import's may have had \r\n.
    [Test]
    public async Task A_box_of_several_lines_shows_its_text_whatever_its_line_breaks_were()
    {
        await using var page = await ScriptPage.OpenAsync(edge, "<textarea id=\"remarks\">Cold room\nshelf 2</textarea>");
        await page.Page.FocusAsync("#remarks");

        (await page.EvaluateAsync<bool>("window.tinapayan.showUntyped(document.getElementById('remarks'), 'Cold room\\r\\nshelf 2', 'Dry store', false)")).Should().BeTrue();

        (await page.ValueOfAsync("#remarks")).Should().Be("Dry store");
    }
}
