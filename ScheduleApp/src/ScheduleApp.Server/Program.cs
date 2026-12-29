using Tinapayan.Shared.Postgres;
using ScheduleApp.Server;
using ScheduleApp.Server.Certificates;

// The log's file is the server's alone: a command run beside it says what it has to on its own output.
await using var file = ServerCommands.IsAsked(args) ? null : ServerLogFile.Open(ServerLogFile.FolderFor(args));
try
{
    // The database is made ready as the server starts (DatabaseBeforeServing); the commands below never start it.
    var app = ServerHost.Build(args, builder =>
    {
        builder.Services.AddHostedService<DatabaseBeforeServing>();
        if (file is not null)
        {
            builder.Logging.WriteTo(file);
        }
    });

    // --fingerprint prints the certificate's fingerprint (making the certificate first if there's none) and stops: what
    // Setup-Server.ps1 prints for each PC to pin (docs/adr/0003).
    var fingerprint = ServerCertificate.FingerprintOf(ServerCertificate.LoadOrCreate(ServerHost.DataFolder(app.Configuration)));
    if (args.Contains(ServerCommands.Fingerprint))
    {
        Console.WriteLine(fingerprint);
        return;
    }

    // --reset-password <user> gives a user a new password, read from the first line of standard input, and stops (PasswordReset).
    if (Array.IndexOf(args, ServerCommands.ResetPassword) is var reset and >= 0)
    {
        await PasswordReset.CommandAsync(app, args.ElementAtOrDefault(reset + 1));
        return;
    }

    // --update-database brings the database up to this build, says what it did, and stops (DatabaseUpdateRun).
    if (DatabaseUpdateCommand.IsAsked(args))
    {
        Environment.ExitCode = await DatabaseUpdateRun.CommandAsync(app);
        return;
    }

    var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ScheduleApp.Server");
    ServerLog.Starting(log, fingerprint);
    await ServerHost.RunAsync(app);
}
catch (Exception failure) when (file is not null)
{
    // Settings or a certificate that can't be read stop it before the host, which logs the rest, is there.
    file.Fatal(failure, "ScheduleApp Server stopped");
    throw;
}
