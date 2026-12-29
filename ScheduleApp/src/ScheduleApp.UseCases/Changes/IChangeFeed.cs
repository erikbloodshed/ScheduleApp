namespace ScheduleApp.UseCases.Changes;

/// <summary>
/// Where a use case says what it changed, once its transaction has committed (docs/adr/0005): ScheduleApp Server tells every
/// signed-in app, which reloads what it shows through the use cases, with its own rights. Only the kind and the id travel,
/// never the record. A failure to tell is the feed's own to log: the save it follows has happened.
/// </summary>
public interface IChangeFeed
{
    void Published(ChangeArea area, long id);
}
