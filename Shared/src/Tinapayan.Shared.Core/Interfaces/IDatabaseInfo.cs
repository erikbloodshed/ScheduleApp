namespace Tinapayan.Shared.Core.Interfaces;

/// <summary>Which database the app has open and where, and the PostgreSQL that holds it, for Settings' About.</summary>
public interface IDatabaseInfo
{
    DatabasePlace Place { get; }

    /// <summary>PostgreSQL's version as it says it itself, such as 19.1.</summary>
    Task<string> ReadServerVersionAsync(CancellationToken cancellationToken);
}

/// <param name="Database">The database's name.</param>
/// <param name="Section">The app's section of it, its schema (docs/adr/0002-one-database-a-section-an-app.md).</param>
/// <param name="Server">The PC PostgreSQL is on, by its name even when it's this one, and its port.</param>
public sealed record DatabasePlace(string Database, string Section, string Server);
