using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A table (SfGrid) that has gone before .NET answers its script leaves no error of the page's (syncfusion-grid.js), and any
/// other failure still does. Over Syncfusion's own script, so an upgrade that puts it right itself, or moves what's changed,
/// fails here.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class GoneGridTests(EdgeBrowser edge)
{
    /// <summary>A table as SfGrid draws one, its one row ending above the table's foot.</summary>
    private const string Table =
        """
        <div id="grid" class="e-grid">
          <div class="e-gridheader"><div class="e-headercontent"><table class="e-table">
            <thead><tr class="e-columnheader"><th class="e-headercell">Item</th></tr></thead>
          </table></div></div>
          <div class="e-gridcontent"><div class="e-content" style="height: 200px"><table class="e-table">
            <tbody><tr class="e-row"><td class="e-rowcell">Flour</td></tr></tbody>
          </table></div></div>
        </div>
        """;

    /// <summary>What .NET answers a call to an object it no longer knows, as Blazor hands it to the page.</summary>
    private const string Gone =
        "System.ArgumentException: There is no tracked object with id '42'. Perhaps the DotNetObjectReference instance was already disposed. (Parameter 'dotNetObjectId')";

    // Starts the table's script as SfGrid does, with a link to .NET that refuses all it's asked, asks one thing more of the link
    // when there's a method to, and gives back the failures nothing caught. The browser tells of those once the page is idle, in
    // the order they came, so a last one of the test's own says when it has told them all.
    private const string Draw =
        """
        async ([refusal, method]) => {
            const link = { invokeMethodAsync: name => Promise.reject(new Error(`${name}: ${refusal}`)) };
            const uncaught = [];
            const told = new Promise(done => addEventListener("unhandledrejection", e => {
                e.preventDefault();
                if (e.reason === "the last") {
                    done();
                } else {
                    uncaught.push(e.reason.message);
                }
            }));
            window.sfBlazor.Grid.initialize("grid-1", document.getElementById("grid"), {}, link, null);
            if (method) {
                link.invokeMethodAsync(method);
            }
            setTimeout(() => Promise.reject("the last"));
            await told;
            return uncaught;
        }
        """;

    [Test]
    public async Task Syncfusions_own_script_leaves_a_gone_tables_refusal_uncaught() =>
        (await UncaughtAsync(ignoring: false, Gone)).Should().NotBeEmpty(
            "syncfusion-grid.js is there for it: once Syncfusion's script catches it, the file and what calls it can go");

    [Test]
    public async Task A_gone_tables_refusal_is_no_error_of_the_pages() =>
        (await UncaughtAsync(ignoring: true, Gone)).Should().BeEmpty();

    [Test]
    [Arguments("System.InvalidOperationException: The table has no rows.", null, "LastRowBorder")]
    [Arguments(Gone, "RowSelected", "RowSelected")]
    public async Task Any_other_failure_still_is(string refusal, string? method, string reported) =>
        (await UncaughtAsync(ignoring: true, refusal, method)).Should().NotBeEmpty().And.AllBe($"{reported}: {refusal}");

    private async Task<string[]> UncaughtAsync(bool ignoring, string refusal, string? method = null)
    {
        await using var page = await ScriptPage.OpenAsync(edge, Table);
        await page.LoadSyncfusionAsync("sfgrid");
        if (ignoring)
        {
            // As an app's syncfusion.js does, once Syncfusion's scripts are in.
            await page.EvaluateAsync("async () => (await import(`${document.baseURI}_content/Tinapayan.Shared.Components/syncfusion-grid.js`)).ignoreGoneGrids()");
        }

        return await page.EvaluateAsync<string[]>(Draw, (string?[])[refusal, method]);
    }
}
