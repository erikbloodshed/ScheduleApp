using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Presentation.App;

/// <summary>A card of About as it's shown.</summary>
/// <param name="Problem">Why what had to be asked for isn't there; null when nothing went wrong.</param>
public sealed record AboutCard(string Title, IReadOnlyList<AboutFact> Facts, string? Problem = null);

/// <summary>
/// Settings' About (docs/adr/0011-about.md): which build of the app this is, what it runs on, and the database and servers it
/// uses, a card for each <see cref="IAboutPart"/>. One that can't be read says why, and the others show all the same: About is
/// looked at when something doesn't work.
/// </summary>
public sealed class AboutState : ScreenState
{
    private readonly IReadOnlyList<IAboutPart> _parts;
    private readonly ILogger _logger;

    public AboutState(IEnumerable<IAboutPart> parts, ILogger logger)
        : base(logger)
    {
        _parts = [.. parts];
        _logger = logger;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
    }

    public ScreenCommand LoadCommand { get; }

    private IReadOnlyList<AboutCard> _cards = [];

    public IReadOnlyList<AboutCard> Cards { get => _cards; private set => RaiseAndSetIfChanged(ref _cards, value); }

    /// <summary>Every card in plain text, to paste into a message asking for help.</summary>
    public string Text => string.Join(Environment.NewLine + Environment.NewLine, Cards.Select(card => string.Join(
        Environment.NewLine,
        [card.Title, .. card.Facts.Select(fact => $"{fact.Label}: {fact.Value}"), .. card.Problem is { } problem ? [problem] : Array.Empty<string>()])));

    /// <summary>Says the text was copied, or that it couldn't be: the page copies it.</summary>
    public void SayCopied(bool copied)
    {
        // Cleared first: the same words again wouldn't be a change, and so wouldn't show.
        (SuccessMessage, ErrorMessage) = (null, null);
        SuccessMessage = copied ? "Copied." : null;
        ErrorMessage = copied ? null : "Windows didn't let the app copy it. Try again.";
    }

    private async Task LoadAsync()
    {
        Cards = [.. _parts.Select(part => new AboutCard(part.Title, part.Known))];
        Cards = await Task.WhenAll(_parts.Select(AskAsync));
    }

    private async Task<AboutCard> AskAsync(IAboutPart part)
    {
        try
        {
            return new AboutCard(part.Title, [.. part.Known, .. await part.AskAsync(CancellationToken.None)]);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "About couldn't read all of {Part}", part.Title);
            return new AboutCard(part.Title, part.Known, Failure.Of(ex).Text);
        }
    }
}
