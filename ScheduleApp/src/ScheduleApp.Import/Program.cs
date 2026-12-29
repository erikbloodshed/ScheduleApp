using System.Data.Common;
using Microsoft.Data.SqlClient;
using ScheduleApp.Import;
using Tinapayan.Shared.Core.Rules;

// The one-time copy of the earlier ScheduleApp's database (docs/import.md).
//   ScheduleApp.Import --settings <the earlier app's appsettings.json> [--shared <its shared.appsettings.json>] --to <PostgreSQL connection> [--from <SQL Server connection>]
var given = args.Chunk(2).Where(pair => pair.Length == 2).ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);
if (args.Length % 2 != 0 || given.Keys.Except(["--settings", "--shared", "--to", "--from"], StringComparer.OrdinalIgnoreCase).Any()
    || !given.TryGetValue("--settings", out var settingsPath) || !given.TryGetValue("--to", out var to))
{
    Console.Error.WriteLine("ScheduleApp.Import --settings <the earlier app's appsettings.json> [--shared <its shared.appsettings.json>] --to <PostgreSQL connection> [--from <SQL Server connection>]");
    return 2;
}

try
{
    var shared = given.GetValueOrDefault("--shared") ?? EarlierSettings.SharedOnThisPc;
    if (given.ContainsKey("--shared") && !File.Exists(shared))
    {
        throw new BusinessRuleException($"There's no file {shared}.");
    }

    var file = new EarlierSettings(settingsPath, shared);
    Console.WriteLine($"Settings: {settingsPath}{(File.Exists(shared) ? $", and over it {shared}" : null)}");
    var settings = file.Read();
    var from = given.GetValueOrDefault("--from") ?? file.ConnectionString ?? throw new BusinessRuleException("The settings name no database: say which with --from.");
    var target = new NewDatabase(to);
    await target.EnsureReadyAsync();

    var source = new SqlConnectionStringBuilder(from);
    Console.WriteLine($"Reading {source.InitialCatalog} on {source.DataSource}. It's only read, never changed.");
    var earlier = await EarlierDatabase.OpenAsync(from);
    var (data, users) = (await earlier.ReadAsync(), await earlier.ReadUsersAsync());
    Console.WriteLine("Writing the new database, and reading it back.");
    Console.WriteLine();
    var isKept = await target.WriteAsync(data, users, settings, kept => ImportCheck.Run(data, kept, settings, Console.Out));
    Console.WriteLine();
    Console.WriteLine(isKept
        ? $"Done. {users.Count} sign-in{(users.Count == 1 ? string.Empty : "s")} brought over with their passwords, as administrators."
        : "Nothing was kept: what came back isn't what was read.");
    return isKept ? 0 : 1;
}
catch (Exception ex) when (ex is BusinessRuleException or DbException or InvalidOperationException or Microsoft.EntityFrameworkCore.DbUpdateException)
{
    Console.Error.WriteLine($"Nothing was brought over. {ex.Message}{(ex.InnerException is { } inner ? $" {inner.Message}" : null)}");
    return 1;
}
