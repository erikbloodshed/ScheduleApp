using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Tests.Common.Fixtures;

/// <summary>The changes a use case published (docs/adr/0005), in order, for a test to check.</summary>
public sealed class RecordedChanges : IChangeFeed
{
    private readonly List<(ChangeArea Area, long Id)> _published = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<(ChangeArea Area, long Id)> Published
    {
        get
        {
            lock (_lock)
            {
                return [.. _published];
            }
        }
    }

    void IChangeFeed.Published(ChangeArea area, long id)
    {
        lock (_lock)
        {
            _published.Add((area, id));
        }
    }
}
