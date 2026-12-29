using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// The headings kept above a table's rows as they scroll (base.css's table-card-lines): one piece no row shows through, the
/// lines between them going on down the rows. Columns that share a box end between two pixels at most of its widths, where
/// headings each kept there for themselves left slivers of the rows between them.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class FixedHeadingTests(EdgeBrowser edge)
{
    private const string Markup =
        """
        <div class="table-card-lines" id="pane" style="height: 300px">
            <table class="line-grid">
                <thead><tr><th></th><th></th><th style="width: 84px"></th><th style="width: 84px"></th><th></th><th></th><th></th></tr></thead>
                <tbody style="background: red"><tr style="height: 2000px"><td></td><td></td><td></td><td></td><td></td><td></td><td></td></tr></tbody>
            </table>
        </div>
        """;

    // What's wrong in a picture of the page: the red of the rows within the headings, or their lines at other pixels than the rows'.
    private const string WhatIsWrong =
        """
        async picture => {
            const image = await createImageBitmap(await (await fetch(`data:image/png;base64,${picture}`)).blob());
            const drawing = new OffscreenCanvas(image.width, image.height).getContext("2d");
            drawing.drawImage(image, 0, 0);
            const pane = document.getElementById("pane").getBoundingClientRect(), heading = document.querySelector("th").getBoundingClientRect();
            const across = y => {
                const { data } = drawing.getImageData(Math.ceil(pane.left), Math.round(y), document.getElementById("pane").clientWidth, 1);
                return Array.from({ length: data.length / 4 }, (_, x) => data.slice(x * 4, x * 4 + 3).join());
            };
            const red = "255,0,0", inHeading = across(heading.top + 5), inRows = across(heading.bottom + 50);
            const line = inRows.find(colour => colour !== red);
            const linesOf = colours => colours.flatMap((colour, x) => colour === line ? [x] : []).join(" ");
            return [
                inHeading.includes(red) ? "the rows show through" : "",
                linesOf(inHeading) === linesOf(inRows) ? "" : `lines at ${linesOf(inHeading)}, the rows' at ${linesOf(inRows)}`,
            ].filter(Boolean).join("; ");
        }
        """;

    [Test]
    [Arguments(0)]
    [Arguments(333)]
    public async Task No_row_shows_through_the_headings_at_any_width(int scrolledTo)
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.AddStylesAsync();
        await page.EvaluateAsync("top => { document.getElementById('pane').scrollTop = top; }", scrolledTo);

        List<string> wrong = [];
        for (var width = 700; width < 800; width += 9)
        {
            await page.EvaluateAsync("width => { document.getElementById('pane').style.width = `${width}px`; }", width);
            var seen = await page.EvaluateAsync<string>(WhatIsWrong, Convert.ToBase64String(await page.Page.ScreenshotAsync()));
            if (seen.Length > 0)
            {
                wrong.Add($"{width}px wide: {seen}");
            }
        }

        wrong.Should().BeEmpty();
    }
}
