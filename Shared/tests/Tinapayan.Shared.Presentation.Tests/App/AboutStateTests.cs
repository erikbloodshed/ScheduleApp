using AwesomeAssertions;
using Serilog.Core;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.App;

namespace Tinapayan.Shared.Presentation.Tests.App;

/// <summary>Settings' About: a card for each part, one that can't be read saying why beside the others, and all of it as text.</summary>
public class AboutStateTests
{
    [Test]
    public async Task Each_part_is_a_card_in_the_order_given_with_what_it_had_to_ask_for_last()
    {
        var state = new AboutState([new Part("Cafe", [new("Version", "1.0.5")]), new Part("Database", [new("Name", "cafe")], () => [new("PostgreSQL", "19.1")])], Logger.None);

        await state.LoadCommand.ExecuteAsync();

        state.Cards.Select(card => card.Title).Should().Equal("Cafe", "Database");
        state.Cards[1].Facts.Should().Equal(new AboutFact("Name", "cafe"), new AboutFact("PostgreSQL", "19.1"));
        state.Cards.Should().OnlyContain(card => card.Problem == null);
    }

    [Test]
    public async Task A_part_that_cant_be_read_says_why_and_keeps_what_was_known_and_the_others()
    {
        var state = new AboutState(
            [new Part("Database", [new("Name", "cafe")], () => throw new TimeoutException()), new Part("Cafe", [new("Version", "1.0.5")])], Logger.None);

        await state.LoadCommand.ExecuteAsync();

        state.Cards[0].Facts.Should().Equal(new AboutFact("Name", "cafe"));
        state.Cards[0].Problem.Should().Be(Failure.TimedOutText);
        state.Cards[1].Facts.Should().ContainSingle();
        state.ErrorMessage.Should().BeNull("the card says it");
    }

    [Test]
    public async Task Its_text_has_every_card_and_what_went_wrong()
    {
        var state = new AboutState(
            [new Part("Cafe", [new("Version", "1.0.5"), new(".NET", "11.0.0")]), new Part("Database", [new("Name", "cafe")], () => throw new TimeoutException())], Logger.None);

        await state.LoadCommand.ExecuteAsync();

        state.Text.ReplaceLineEndings("\n").Should().Be($"Cafe\nVersion: 1.0.5\n.NET: 11.0.0\n\nDatabase\nName: cafe\n{Failure.TimedOutText}");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public void Each_copy_says_how_it_went_though_the_last_went_the_same(bool copied)
    {
        var state = new AboutState([], Logger.None);
        var said = new List<string>();
        state.PropertyChanged += (_, e) =>
        {
            if ((e.PropertyName == nameof(AboutState.SuccessMessage) ? state.SuccessMessage : state.ErrorMessage) is { } message)
            {
                said.Add(message);
            }
        };

        state.SayCopied(copied);
        state.SayCopied(copied);

        said.Should().HaveCount(2);
    }

    private sealed class Part(string title, IReadOnlyList<AboutFact> known, Func<IReadOnlyList<AboutFact>>? asked = null) : IAboutPart
    {
        public string Title => title;

        public IReadOnlyList<AboutFact> Known => known;

        public async Task<IReadOnlyList<AboutFact>> AskAsync(CancellationToken cancellationToken)
        {
            await Task.Yield();
            return asked?.Invoke() ?? [];
        }
    }
}
