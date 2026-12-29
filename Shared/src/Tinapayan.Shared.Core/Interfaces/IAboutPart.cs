namespace Tinapayan.Shared.Core.Interfaces;

/// <summary>
/// A card of Settings' About (docs/adr/0011-about.md): the app itself, its database, its server, the shop's other apps it asks.
/// An app registers its own, shown in the order they're registered.
/// </summary>
public interface IAboutPart
{
    string Title { get; }

    /// <summary>What's known without asking anything, shown at once and kept when the rest can't be read.</summary>
    IReadOnlyList<AboutFact> Known { get; }

    /// <summary>What has to be asked for, shown after the rest: nothing, unless the part says otherwise.</summary>
    Task<IReadOnlyList<AboutFact>> AskAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AboutFact>>([]);
}

/// <summary>One line of a card: never a password or a key, as it's shown and copied to whoever is asked for help.</summary>
public sealed record AboutFact(string Label, string Value);
