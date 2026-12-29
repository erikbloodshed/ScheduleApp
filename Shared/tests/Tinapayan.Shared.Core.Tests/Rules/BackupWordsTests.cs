using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Core.Tests.Rules;

public sealed class BackupWordsTests
{
    [Test]
    public void Every_refusal_names_the_app_it_is_said_by()
    {
        var words = new BackupWords("Bakeshop");

        string[] said =
        [
            words.ProvedNotThisAppsText, words.NotThisAppsText, words.LaterVersionText,
            words.DatabaseFromLaterVersionText, words.DatabaseNotThisAppsText,
        ];

        said.Should().OnlyContain(text => text.Contains("Bakeshop")).And.OnlyHaveUniqueItems();
    }
}
