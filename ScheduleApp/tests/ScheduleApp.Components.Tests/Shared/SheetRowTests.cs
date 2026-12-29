using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using ScheduleApp.Components.Shared;

namespace ScheduleApp.Components.Tests.Shared;

/// <summary>
/// A list card draws only the rows in view, working out which from the height of one: as the style sheet has it, or the
/// list would stop short of its last rows, or run on past them.
/// </summary>
public partial class SheetRowTests
{
    [Test]
    public void A_rows_height_is_the_style_sheets()
    {
        var css = File.ReadAllText(StyleSheet());

        LineRow().Match(css).Groups[1].Value.Should().Be(SheetRow.Height.ToString(CultureInfo.InvariantCulture));
        css.Should().Contain("--sheet-row: var(--line-row);");
    }

    private static string StyleSheet([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../../src/ScheduleApp.Components/wwwroot/app.css"));

    [GeneratedRegex(@"--line-row: ([\d.]+)px;")]
    private static partial Regex LineRow();
}
