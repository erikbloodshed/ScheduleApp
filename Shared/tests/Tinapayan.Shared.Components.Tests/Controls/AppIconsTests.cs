using AwesomeAssertions;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// Each of the app's icons is one of Bootstrap's: checked against the stylesheet the page loads, so a name mistyped, or one
/// a newer version renames or drops, fails here, not as a blank on a screen.
/// </summary>
public class AppIconsTests
{
    [Test]
    public void Every_icon_is_one_the_stylesheet_draws()
    {
        var icons = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bootstrap-icons.min.css"));

        Enum.GetValues<AppIcon>().Should().AllSatisfy(icon =>
        {
            var css = AppIcons.CssOf(icon);
            css.Should().StartWith("glyph bi bi-");
            icons.Should().Contain($".{css.Split(' ')[^1]}::before{{", $"the stylesheet draws {icon}");
        });
    }
}
