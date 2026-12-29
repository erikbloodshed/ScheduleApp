namespace ScheduleApp.Server;

/// <summary>What ScheduleApp Server writes to its log, as source-generated messages.</summary>
internal static partial class ServerLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "ScheduleApp Server is starting; its certificate's fingerprint is {Fingerprint}")]
    public static partial void Starting(ILogger logger, string fingerprint);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PostgreSQL isn't ready yet, so ScheduleApp Server waits for it: {Reason}")]
    public static partial void WaitingForPostgres(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Brought the database up to date: {Count} updates applied; the backup taken first: {Backup}")]
    public static partial void DatabaseUpdated(ILogger logger, int count, string backup);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The apps weren't told of a change to {Area} {Id}")]
    public static partial void ChangeNotSent(ILogger logger, Exception exception, string area, long id);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Method} {Path} failed")]
    public static partial void RequestFailed(ILogger logger, Exception exception, string method, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "{What}")]
    public static partial void Backups(ILogger logger, string what);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{What}")]
    public static partial void BackupsProblem(ILogger logger, Exception? exception, string what);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The backups couldn't be looked at; the next hour tries again")]
    public static partial void BackupRoundFailed(ILogger logger, Exception exception);
}
