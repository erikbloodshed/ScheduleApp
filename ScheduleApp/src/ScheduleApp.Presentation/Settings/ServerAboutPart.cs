using Tinapayan.Shared.Core.Interfaces;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Status;

namespace ScheduleApp.Presentation.Settings;

/// <summary>About's card on ScheduleApp Server (TinapayanSystems' docs/adr/0011-about.md): where this PC reaches it, and what it says of itself and its database.</summary>
public sealed class ServerAboutPart(IServerLink link, IServerAbout server) : IAboutPart
{
    public string Title => "ScheduleApp Server";

    public IReadOnlyList<AboutFact> Known => [new("Address", link.Address)];

    public async Task<IReadOnlyList<AboutFact>> AskAsync(CancellationToken cancellationToken)
    {
        var about = await server.GetAsync(cancellationToken);
        return
        [
            new("Version", about.Version),
            new("Computer", about.Computer),
            new("Windows", about.Windows),
            new(".NET", about.DotNet),
            new("Database", about.Database),
            new("Section", about.Section),
            new("Database Server", about.DatabaseServer),
            new("PostgreSQL", about.PostgresVersion),
        ];
    }
}
