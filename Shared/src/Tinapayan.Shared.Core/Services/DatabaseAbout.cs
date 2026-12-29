using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Core.Services;

/// <summary>About's card on the database an app opens itself.</summary>
/// <param name="backupsFolder">Where the app keeps its backups.</param>
public sealed class DatabaseAbout(IDatabaseInfo database, string backupsFolder) : IAboutPart
{
    public string Title => "Database";

    public IReadOnlyList<AboutFact> Known =>
    [
        new("Name", database.Place.Database),
        new("Section", database.Place.Section),
        new("Server", database.Place.Server),
        new("Backups", backupsFolder),
    ];

    public async Task<IReadOnlyList<AboutFact>> AskAsync(CancellationToken cancellationToken) =>
        [new("PostgreSQL", await database.ReadServerVersionAsync(cancellationToken))];
}
