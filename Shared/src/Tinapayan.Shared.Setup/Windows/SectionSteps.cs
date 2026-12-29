using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// The database the shop's apps share made, where no app's setup has yet, and this app's section in it (the repository's
/// docs/adr/0002 and 0004), as postgres, whose the database stays: the app's role owns its section and may make the ones a
/// restore works in, and nobody else is let in, so one app's role can't open another's section. A database of another name is
/// the app's own (<paramref name="isShared"/> false), so it's its role's, which an update copies whole. Undone by dropping
/// what it made.
/// </summary>
public sealed class MakeSectionStep(PostgresTarget superuser, string database, bool isShared, string section, string role, string title) : ITransactionStep
{
    private bool databaseExisted;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var undo = await DropSectionUndo.OfMakingAsync(context, superuser, database, section, role, ct).ConfigureAwait(false);
        databaseExisted = undo.DatabaseExisted;
        return StepChanges.UndoneBy(undo);
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (!databaseExisted)
        {
            await Psql.RunAsync(context, superuser, $"CREATE DATABASE \"{Psql.Name(database)}\" {(isShared ? "" : $"OWNER \"{Psql.Name(role)}\" ")}TEMPLATE template0 ENCODING 'UTF8'", ct).ConfigureAwait(false);
            context.Faults.At("database made");
            await Psql.RunInAsync(context, superuser, database,
                $"REVOKE ALL ON DATABASE \"{Psql.Name(database)}\" FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC", ct).ConfigureAwait(false);
        }

        await Psql.RunInAsync(context, superuser, database,
            $"""
            GRANT CONNECT, CREATE, TEMPORARY ON DATABASE "{Psql.Name(database)}" TO "{Psql.Name(role)}";
            CREATE SCHEMA IF NOT EXISTS "{Psql.Name(section)}" AUTHORIZATION "{Psql.Name(role)}"
            """, ct).ConfigureAwait(false);
        context.Faults.At("section made");
    }
}

/// <summary>What the steps on a section ask of PostgreSQL.</summary>
internal static class Sections
{
    public static async Task<bool> IsThereAsync(TransactionContext context, PostgresTarget target, string database, string section, CancellationToken ct) =>
        await Psql.RunInAsync(context, target, database, $"SELECT count(*) FROM pg_namespace WHERE nspname = '{Psql.Name(section)}'", ct).ConfigureAwait(false) == "1";

    public static async Task<bool> HoldsTablesAsync(TransactionContext context, PostgresTarget target, string database, string section, CancellationToken ct) =>
        await Psql.RunInAsync(context, target, database, $"SELECT count(*) > 0 FROM pg_tables WHERE schemaname = '{Psql.Name(section)}'", ct).ConfigureAwait(false) == "t";
}

/// <summary>
/// A section setup made dropped again with what's in it, and the database too where setup made it and no other app has
/// moved in since; what was there before left as it is.
/// </summary>
public sealed record DropSectionUndo(PostgresTarget Superuser, string Database, string Section, string Role, bool DatabaseExisted, bool SectionExisted, bool RoleHadRights) : UndoAction
{
    /// <summary>What undoes making <paramref name="section"/>, from what's there before it's made.</summary>
    public static async Task<DropSectionUndo> OfMakingAsync(
        TransactionContext context, PostgresTarget superuser, string database, string section, string role, CancellationToken ct)
    {
        var databaseExisted = await Psql.DatabaseExistsAsync(context, superuser, database, ct).ConfigureAwait(false);
        var sectionExisted = databaseExisted && await Sections.IsThereAsync(context, superuser, database, section, ct).ConfigureAwait(false);
        var roleHadRights = databaseExisted && await Psql.RunInAsync(context, superuser, database,
            $"SELECT count(*) FROM pg_roles WHERE rolname = '{Psql.Name(role)}' AND has_database_privilege(oid, current_database(), 'CREATE')", ct).ConfigureAwait(false) == "1";
        return new DropSectionUndo(superuser, database, section, role, databaseExisted, sectionExisted, roleHadRights);
    }

    public override string Describe() => SectionExisted
        ? $"Left {Section}, the app's section of the database {Database}, as it was"
        : $"Dropped {Section}, the app's section of the database {Database}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (SectionExisted || !await Psql.DatabaseExistsAsync(context, Superuser, Database, ct).ConfigureAwait(false))
        {
            return;
        }

        // The role may not have been made yet, where one step makes both.
        var isRoleThere = await Psql.RunAsync(context, Superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{Psql.Name(Role)}'", ct).ConfigureAwait(false) == "1";
        await Psql.RunInAsync(context, Superuser, Database,
            $"""
            DROP SCHEMA IF EXISTS "{Psql.Name(Section)}" CASCADE;
            {(RoleHadRights || !isRoleThere ? "" : $"REVOKE ALL ON DATABASE \"{Psql.Name(Database)}\" FROM \"{Psql.Name(Role)}\"")}
            """, ct).ConfigureAwait(false);
        var others = await Psql.RunInAsync(context, Superuser, Database,
            "SELECT count(*) FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public')", ct).ConfigureAwait(false);
        if (!DatabaseExisted && others == "0")
        {
            await Psql.RunAsync(context, Superuser, $"DROP DATABASE IF EXISTS \"{Psql.Name(Database)}\" WITH (FORCE)", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The role the app's API reads as let read the app's section, and no other app's: what's there, and whatever the app's role
/// makes in this database from now on, a restore's copy of the section included. The right to read every table on the server,
/// which it had before the apps shared one, is taken from it. Undone by putting both as they were.
/// </summary>
public sealed class ReaderAccessStep(PostgresTarget superuser, string database, string section, string role, string reader, string title) : ITransactionStep
{
    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        if (!await Psql.DatabaseExistsAsync(context, superuser, database, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The database {database} isn't there yet: open the app once, which makes it, then run setup again.");
        }

        var readAll = await Psql.RunAsync(context, superuser,
            $"SELECT count(*) FROM pg_auth_members WHERE roleid = 'pg_read_all_data'::regrole AND member = (SELECT oid FROM pg_roles WHERE rolname = '{Psql.Name(reader)}')",
            ct).ConfigureAwait(false) != "0";
        var hadAccess = await Psql.RunInAsync(context, superuser, database,
            $"""
            SELECT count(*) FROM pg_shdepend
            WHERE refclassid = 'pg_authid'::regclass AND refobjid = (SELECT oid FROM pg_roles WHERE rolname = '{Psql.Name(reader)}')
                AND deptype = 'a' AND dbid = (SELECT oid FROM pg_database WHERE datname = current_database())
            """, ct).ConfigureAwait(false) != "0";
        return StepChanges.UndoneBy(new ReaderAccessUndo(superuser, database, reader, readAll, hadAccess));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        await Psql.RunInAsync(context, superuser, database, Grants(database, section, role, reader), ct).ConfigureAwait(false);
        context.Faults.At("reader let in");
    }

    /// <summary>
    /// As New-DatabaseReader.ps1 gives them. The app's tables may still be in the public schema, until the app next opens
    /// and takes them into its section, what's granted on them kept (docs/adr/0002).
    /// </summary>
    public static string Grants(string database, string section, string role, string reader) =>
        $"""
        GRANT CONNECT ON DATABASE "{Psql.Name(database)}" TO "{Psql.Name(reader)}";
        ALTER DEFAULT PRIVILEGES FOR ROLE "{Psql.Name(role)}" GRANT USAGE ON SCHEMAS TO "{Psql.Name(reader)}";
        ALTER DEFAULT PRIVILEGES FOR ROLE "{Psql.Name(role)}" GRANT SELECT ON TABLES TO "{Psql.Name(reader)}";
        DO $$
        DECLARE held name;
        BEGIN
            FOR held IN SELECT nspname FROM pg_namespace WHERE nspname IN ('{Psql.Name(section)}', 'public') LOOP
                EXECUTE format('GRANT USAGE ON SCHEMA %I TO "{Psql.Name(reader)}"', held);
                EXECUTE format('GRANT SELECT ON ALL TABLES IN SCHEMA %I TO "{Psql.Name(reader)}"', held);
            END LOOP;
        END $$;
        REVOKE pg_read_all_data FROM "{Psql.Name(reader)}"
        """;
}

/// <summary>What the API's role could read, as it was: the whole server again, or nothing in this database, so the role can be dropped.</summary>
public sealed record ReaderAccessUndo(PostgresTarget Superuser, string Database, string Reader, bool ReadAll, bool HadAccess) : UndoAction
{
    public override string Describe() => $"Gave the role {Reader} back what it could read";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (await Psql.RunAsync(context, Superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{Psql.Name(Reader)}'", ct).ConfigureAwait(false) == "0")
        {
            return;
        }

        if (!HadAccess && await Psql.DatabaseExistsAsync(context, Superuser, Database, ct).ConfigureAwait(false))
        {
            // It owns nothing: this takes away what it was granted here, the default grants included.
            await Psql.RunInAsync(context, Superuser, Database, $"DROP OWNED BY \"{Psql.Name(Reader)}\"", ct).ConfigureAwait(false);
        }

        if (ReadAll)
        {
            await Psql.RunAsync(context, Superuser, $"GRANT pg_read_all_data TO \"{Psql.Name(Reader)}\"", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The app's section of a database the shop's apps share copied to setup's rollback folder before the new app's
/// --update-database updates it: pg_dump writes it out, so no other app is put out of the database, as a copy of the whole
/// would. Undone by putting the copy in the section's place; the copy goes with the folder.
/// </summary>
public sealed class CopySectionStep(PostgresTarget target, string database, string section, string title) : ITransactionStep
{
    private string? copy;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        copy = null;
        if (!await Psql.DatabaseExistsAsync(context, target, database, ct).ConfigureAwait(false))
        {
            // Dropped by someone since the install: the app makes it again as it updates it.
            return StepChanges.UndoneBy(new DropDatabaseUndo(target, database, Existed: false));
        }

        copy = await Sections.HoldsTablesAsync(context, target, database, section, ct).ConfigureAwait(false) ? context.NewCopyPath($"{section}.backup") : null;
        return StepChanges.UndoneBy(new RestoreSectionUndo(target, database, section, copy));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (copy is null)
        {
            detail?.Report("nothing there yet to copy");
            return;
        }

        // Written under another name first: a copy cut short is never taken for the section as it was.
        await Psql.RunToolAsync(context, target, "pg_dump", database, ["--format=custom", "--schema", section, "--file", copy + ".partial"], ct).ConfigureAwait(false);
        context.Faults.At("section dumped");
        File.Move(copy + ".partial", copy);
        context.Faults.At("section copied");
    }
}

/// <summary>
/// The app's section put back from its copy: what the update left renamed aside, the copy restored in its place, all or
/// nothing, and only then what was aside dropped, so one cut short is done again from the start. With no copy there was
/// nothing in the section, and it's emptied; with one that was never finished, nothing had changed.
/// </summary>
public sealed record RestoreSectionUndo(PostgresTarget Target, string Database, string Section, string? Copy) : UndoAction
{
    public override string Describe() => $"Put {Section}, the app's section of the database {Database}, back as it was before the update";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if ((Copy is not null && !File.Exists(Copy)) || !await Psql.DatabaseExistsAsync(context, Target, Database, ct).ConfigureAwait(false))
        {
            return;
        }

        var section = Psql.Name(Section);
        var aside = $"{section}_undone";
        await Psql.RunInAsync(context, Target, Database,
            $"""
            SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid();
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = '{aside}') AND EXISTS (SELECT FROM pg_namespace WHERE nspname = '{section}') THEN
                    ALTER SCHEMA "{section}" RENAME TO "{aside}";
                END IF;
            END $$;
            DROP SCHEMA IF EXISTS "{section}" CASCADE
            """, ct).ConfigureAwait(false);
        if (Copy is null)
        {
            await Psql.RunInAsync(context, Target, Database, $"CREATE SCHEMA \"{section}\"", ct).ConfigureAwait(false);
        }
        else
        {
            await Psql.RunToolAsync(context, Target, "pg_restore", Database, ["--no-owner", "--exit-on-error", "--single-transaction", Copy], ct).ConfigureAwait(false);
        }

        await Psql.RunInAsync(context, Target, Database, $"DROP SCHEMA IF EXISTS \"{aside}\" CASCADE", ct).ConfigureAwait(false);
    }
}

/// <summary>The database the data was moved from let be written to again, as the app before this one will.</summary>
public sealed record ReopenDatabaseUndo(PostgresTarget Target, string Database) : UndoAction
{
    /// <summary>
    /// How the comment begins that the app gives a database its data was moved out of (BackupRules.MovedComment: the
    /// apps' setup tests check the two are the same).
    /// </summary>
    public const string MovedComment = "Moved into ";

    /// <summary>
    /// What undoes a move out of <paramref name="database"/>. One that says it was moved from before stays read-only whatever
    /// happens now; one that's read-only without saying so was closed by a move cut short, and is opened again.
    /// </summary>
    public static async Task<StepChanges> OfMoveAsync(TransactionContext context, PostgresTarget target, string? database, CancellationToken ct) =>
        database is not null && await Psql.RunAsync(context, target,
            $"SELECT count(*) FROM pg_database WHERE datname = '{Psql.Name(database)}' AND coalesce(shobj_description(oid, 'pg_database'), '') NOT LIKE '{MovedComment}%'",
            ct).ConfigureAwait(false) == "1"
            ? StepChanges.UndoneBy(new ReopenDatabaseUndo(target, database))
            : StepChanges.None;

    public override string Describe() => $"Let the database {Database} be written to again";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (await Psql.DatabaseExistsAsync(context, Target, Database, ct).ConfigureAwait(false))
        {
            await Psql.RunAsync(context, Target,
                $"""
                ALTER DATABASE "{Psql.Name(Database)}" RESET default_transaction_read_only;
                DO $$
                BEGIN
                    IF (SELECT shobj_description(oid, 'pg_database') LIKE '{MovedComment}%' FROM pg_database WHERE datname = '{Psql.Name(Database)}') THEN
                        COMMENT ON DATABASE "{Psql.Name(Database)}" IS NULL;
                    END IF;
                END $$
                """, ct).ConfigureAwait(false);
        }
    }
}
