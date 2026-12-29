using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A picker's list (PickField) shows as soon as it's made (app.js): Syncfusion's script, its own here, keeps a drop-down's
/// list unseen until its fade is over, which held back what the first letter typed had found.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class PickListTests(EdgeBrowser edge)
{
    private const string Markup =
        """
        <input id="box">
        <div id="picker" class="e-ddl e-popup field cell-field"></div>
        <div id="other" class="e-ddl e-popup"></div>
        """;

    // What Syncfusion's drop-down does as its list opens or closes, and what has been called by the time that returns.
    private const string Animate =
        """
        ([id, name]) => {
            const called = [];
            new sf.base.Animation({ name, duration: 100 }).animate(document.getElementById(id), {
                begin: () => called.push("begin"),
                end: () => called.push("end"),
            });
            return called.join();
        }
        """;

    private static readonly string[] OpenPicker = ["picker", "FadeIn"];

    [Test]
    [Arguments("picker", "FadeIn", "begin,end")]
    [Arguments("picker", "FadeOut", "")]
    [Arguments("other", "FadeIn", "")]
    public async Task A_pickers_list_opens_with_no_wait_and_nothing_else_loses_its_animation(string id, string name, string called)
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.LoadSyncfusionAsync();
        await page.Page.FocusAsync("#box");

        (await page.EvaluateAsync<string>(Animate, (string[])[id, name])).Should().Be(called);
    }

    [Test]
    public async Task A_cursor_taken_before_Syncfusions_script_is_in_leaves_the_next_to_set_it()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.Page.FocusAsync("#box");
        await page.LoadSyncfusionAsync();
        await page.EvaluateAsync("document.activeElement.blur()");
        await page.Page.FocusAsync("#box");

        (await page.EvaluateAsync<string>(Animate, OpenPicker)).Should().Be("begin,end");
    }
}
