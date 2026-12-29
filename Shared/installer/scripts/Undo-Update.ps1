<#
.SYNOPSIS
    Goes back from an update that went wrong: puts the data back as it was just before the update, keeps the updated data
    aside, and installs the older version.

.DESCRIPTION
    The first time a new version of the app opens, it backs the data up (a "Before update" backup) and then brings it
    up to its version (setup does it as it installs, <App>.Maui.exe --update-database). An older version won't
    open data a newer one has updated, and setup won't install an older version over a newer one. So to go back:

      1. Close the app on every PC that uses this data.
      2. Run this, on the PC that holds the database, as the Windows user whose %APPDATA%\postgresql\pgpass.conf has the
         app's role's password (the user the app runs as). With -Setup or -Msi, run it in an administrator PowerShell.

    It asks first, saying when the backup it puts back was taken. Then:

      - The data as it is now (updated) is renamed aside, to <database>_before_undo_<date>_<time>, and kept. Nothing in it
        is deleted: what was saved since the update is there, to copy back by hand if it's needed. In tinapayan, the
        database the shop's apps share (the repository's docs/adr/0004), it's the app's section alone that goes aside,
        to <section>_before_undo_<date>_<time>, and the other apps stay open.
      - The newest Before update backup of the database in the backups folder (or -Backup) is restored as the app's
        database, all or nothing, as the app's own restore does. If it fails, the updated data gets its name back.
        Where the update was the one that moved the data into tinapayan, there's nothing to restore: the
        database it was moved from and kept read-only, is let be written to again, and is the older version's to open.
      - With -Setup, the installed the app is uninstalled (by setup's own copy, as Apps & features would, and any
        MSI from before setup too), and the older setup run with nothing to ask, on the same database, with its
        service, its API say, where this PC had it. -Msi does the same with an older version's MSI, for a version from before setup
       . Without either, it says how: uninstall the app from Settings > Apps, then run the older
        setup; or, for a copy installed with Install-<App>.ps1, run that script from a checkout of the older
        commit.

    The older version then opens the restored data as its own. Installing the newer version again later updates it again,
    after another Before update backup. Drop the database set aside once it's no longer needed (the last line says how).

.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\Undo-Update.ps1 gives it.

.PARAMETER Setup
    The older version's setup (<App>-Setup-<version>.exe), to install in place of the one installed. Needs an
    administrator PowerShell.

.PARAMETER Msi
    The older version's MSI, for a version from before setup, to install in place of the one installed.
    Needs an administrator PowerShell.

.PARAMETER Backup
    The backup to put back. Defaults to the newest Before update backup of the database in -BackupsFolder.

.PARAMETER Database
    The app's database. Defaults to the one setup (or the MSI before it) installed on this PC (HKLM\Software\
    <App>, DatabaseName), or else the one it had to itself (its appsettings.json).

.PARAMETER User
    The PostgreSQL role to work as, the database's owner. Defaults to the app's.

.PARAMETER BackupsFolder
    Where the app keeps its backups. Defaults to %ProgramData%\<App>\Backups.

.PARAMETER PostgresBin
    PostgreSQL's bin folder, with psql and pg_restore. Defaults to PostgreSQL 19's.

.PARAMETER BeforeTheMove
    Go back to the database the data was moved from as it came into tinapayan, though the version installed now isn't known
    to be the one that moved it. What was saved since the move isn't in it: it stays in the section set aside.

.PARAMETER Force
    Goes ahead without asking first.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Undo-Update.ps1 -Setup D:\<App>-Setup-1.0.720.exe
#>
[CmdletBinding()]
param(
    [string]$AppFile,
    [string]$Setup,
    [string]$Msi,
    [string]$Backup,
    [string]$Database,
    [string]$User,
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$BackupsFolder,
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [switch]$BeforeTheMove,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# What the app is, for this script, which is every app's of the shop's that setup installs (the repository's docs/adr/0003).
# Not a default in param(): Windows PowerShell hasn't worked $PSScriptRoot out there when it's run with -File.
if (-not $AppFile) { $AppFile = Join-Path $PSScriptRoot 'app.psd1' }
$about = Import-PowerShellDataFile -LiteralPath $AppFile
$appName, $appRole, $section = $about.Name, $about.Role, $about.Section
$api = $about.Api
if (-not $Database) {
    $installed = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName
    $Database = if ($installed) { $installed } else { $about.EarlierDatabase }
}
if (-not $User) { $User = $appRole }
if (-not $BackupsFolder) { $BackupsFolder = Join-Path $env:ProgramData "$appName\Backups" }

# Where the database is on another PC (setup's "uses another PC's"), nothing here holds the data.
$holder = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseServer -ErrorAction SilentlyContinue).DatabaseServer
# The installer from before setup wrote this PC here too, by name or as localhost.
if ($holder -in 'localhost', '127.0.0.1', '::1', '.', $env:COMPUTERNAME) { $holder = $null }
if ($holder -and $Server -eq 'localhost') {
    throw "$appName's database is on ${holder}: run this there. Here, once that's done, uninstall $appName in Settings > Apps and run the older setup, with --server $holder if it asks nothing."
}

if ($Setup -and $Msi) {
    throw 'Give -Setup or -Msi, not both: -Msi is for a version from before setup.'
}

if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $User -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
$psql = Join-Path $PostgresBin 'psql.exe'
$pgRestore = Join-Path $PostgresBin 'pg_restore.exe'
foreach ($tool in $psql, $pgRestore) {
    if (-not (Test-Path -LiteralPath $tool)) { throw "$tool isn't there. Pass -PostgresBin with PostgreSQL 19's bin folder." }
}

if ($Setup -or $Msi) {
    if ($Setup) { $Setup = (Resolve-Path -LiteralPath $Setup).Path }
    if ($Msi) { $Msi = (Resolve-Path -LiteralPath $Msi).Path }
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Installing the older version needs an administrator: open PowerShell as an administrator and run this again.'
    }
}

$open = @(Get-Process "$appName.Maui" -ErrorAction SilentlyContinue)
if ($open) {
    throw "$appName is open on this PC (process $($open[0].Id)). Close it, and on every other PC that uses this data, then run this again."
}

# A command line tool run with what it writes kept: Windows PowerShell turns a native tool's error output into errors.
function Invoke-Tool([string]$File, [string[]]$Arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& $File @Arguments 2>&1 | ForEach-Object { "$_" })
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }
    [pscustomobject]@{ ExitCode = $exitCode; Output = $output }
}

# A statement on the server's maintenance database (postgres), as the app's role: where a database is renamed, made and
# dropped; or in the database -In names, for what's done to the app's section. --no-password, so a missing pgpass.conf line fails at once rather than waiting at a prompt.
function Invoke-Sql([string]$Sql, [string]$In = 'postgres') {
    $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', $User, '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-c', $Sql)
    if ($run.ExitCode -ne 0) { throw "psql failed: $($run.Output -join ' ')" }
    $run.Output
}

function Test-Database([string]$Name) { (Invoke-Sql "SELECT count(*) FROM pg_database WHERE datname = '$Name'") -eq '1' }

# Everyone out of the database, kept out: the app's role's own connections are ended, and another role's (its API's
# reader, whose idle connections close by themselves after 10 seconds) waited for, for up to 30 seconds.
function Close-Database([string]$Name) {
    Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS false" | Out-Null
    $giveUpAt = (Get-Date).AddSeconds(30)
    while ($true) {
        # As the app's restore asks it (DatabaseBackups.DisconnectEveryoneAsync): how many are in it, ending the role's own.
        $left = (Invoke-Sql ("SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user) FROM pg_stat_activity " +
            "WHERE datname = '$Name' AND pid <> pg_backend_pid() AND backend_type = 'client backend'")) -split '\|' | Select-Object -First 1
        if ($left -eq '0') { return }
        if ((Get-Date) -gt $giveUpAt) {
            Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS true" | Out-Null
            throw "Something else kept using $Name, so nothing was changed. Close it ($(if ($api) { "the $($api.Title), " })pgAdmin, $appName on another PC), then run this again."
        }
        Start-Sleep -Milliseconds 500
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# The backup to put back.

# In the database the shop's apps share (the repository's docs/adr/0004), only this app's section of it is put back, and its
# backups are named after both.
$shared = $Database -eq 'tinapayan'
$earlier = $about.EarlierDatabase
$backToEarlier = $false
$named = if ($shared) { "${Database}_$section" } else { $Database }

if ($Backup) {
    $Backup = (Resolve-Path -LiteralPath $Backup).Path
}
else {
    # BackupRules' names: <database>_<yyyyMMdd>_<HHmmss>_before-update.backup, which sort by when they were taken.
    $found = Get-ChildItem -LiteralPath $BackupsFolder -Filter "${named}_*_before-update.backup" -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match "^$([regex]::Escape($named))_\d{8}_\d{6}_before-update\.backup$" } |
        Sort-Object Name | Select-Object -Last 1
    # Where the version installed is the one that moved the data into the shared database, the one it was moved from is the
    # way back, whatever backups of the section are there: they're from before an earlier undoing.
    if ($shared -and (Test-Database $earlier)) {
        $isKept = Invoke-Sql ("SELECT count(*) FROM pg_db_role_setting WHERE setdatabase = (SELECT oid FROM pg_database WHERE datname = '$earlier') " +
            "AND setrole = 0 AND 'default_transaction_read_only=on' = ANY (setconfig)")
        # Only from the version that moved it, which setup recorded: a later one that changed nothing in the data took no
        # backup either, and going back past the move would lose all that's been saved since.
        $movedBy = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DataMovedBy -ErrorAction SilentlyContinue).DataMovedBy
        $installed = (Get-ItemProperty -LiteralPath "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$appName" -Name DisplayVersion -ErrorAction SilentlyContinue).DisplayVersion
        $backToEarlier = $isKept -eq '1' -and ($BeforeTheMove -or ($movedBy -and $movedBy -eq $installed))
        if ($isKept -eq '1' -and -not $backToEarlier -and -not $found) {
            throw ("The update to the version installed now$(if ($installed) { " ($installed)" }) changed nothing in the data, so there's none to put back, and nothing was changed: " +
                "uninstall $appName in Settings > Apps, then run the older setup. To go back to before the data was moved into $Database$(if ($movedBy) { " (by $movedBy)" }), losing what was saved since, run this with -BeforeTheMove.")
        }
        if ($backToEarlier -or $BeforeTheMove) {
            $found = Get-ChildItem -LiteralPath $BackupsFolder -Filter "${earlier}_*_before-update.backup" -ErrorAction SilentlyContinue |
                Where-Object { $backToEarlier -and $_.Name -match "^$([regex]::Escape($earlier))_\d{8}_\d{6}_before-update\.backup$" } |
                Sort-Object Name | Select-Object -Last 1
        }
    }
    if (-not $found) {
        throw "There's no Before update backup of $Database in $BackupsFolder, so there's nothing to go back to. Pass -Backup with the backup to put back."
    }
    $Backup = $found.FullName
}
$takenAt = if ([IO.Path]::GetFileName($Backup) -match '_(\d{8}_\d{6})_') {
    [datetime]::ParseExact($Matches[1], 'yyyyMMdd_HHmmss', [Globalization.CultureInfo]::InvariantCulture)
} else { (Get-Item -LiteralPath $Backup).LastWriteTime }

# A file pg_restore can't read is refused before anything changes, as the app refuses it.
$listing = Invoke-Tool $pgRestore @('--list', $Backup)
if ($listing.ExitCode -ne 0 -or -not ($listing.Output -match 'dbname:')) {
    throw "$Backup isn't a backup of a whole database, so nothing was changed."
}

if (-not (Test-Database $Database)) {
    throw "There's no database $Database on this server, so there's nothing to go back from. To put a backup on a new PC, use Setup-Database.ps1 -Backup."
}

if ($shared) {
    # A backup of the app's section alone, which is all that goes back into the shared database.
    if (-not $backToEarlier -and -not ($listing.Output -match "\sSCHEMA - $section ")) {
        throw "$Backup is of a database $appName had to itself, not of its section of $Database, so nothing was changed. Restore it in the app, in Settings, Backups."
    }
    $aside = "${section}_before_undo_{0}" -f (Get-Date -Format 'yyyyMMdd_HHmmss')
}
else {
    # Another app's section of the database (the repository's docs/adr/0002) would go aside with this app's, and its backup
    # doesn't hold it.
    $others = Invoke-Sql "SELECT nspname FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public', '$section', '${section}_restoring') ORDER BY nspname" -In $Database
    if ($others) {
        throw "$Database holds other apps' data too ($($others -join ', ')), which this would set aside with $appName's, so nothing was changed. Restore the Before update backup in Settings, Backups instead."
    }
    $aside = '{0}_before_undo_{1}' -f $Database, (Get-Date -Format 'yyyyMMdd_HHmmss')
}

Write-Host "This puts back $appName's data as it was on $($takenAt.ToString('MMMM d, yyyy \a\t h:mm tt')), from:"
Write-Host "  $(if ($backToEarlier) { "the database $earlier, which it was moved from and which was kept read-only" } else { $Backup })"
Write-Host "Anything saved since then isn't in it. The data as it is now is kept aside, as $(if ($shared) { "the section $aside of the database $Database" } else { "the database $aside" })."
if ($Setup -or $Msi) { Write-Host "Then $appName is uninstalled, and $($Setup + $Msi) installed." }
if (-not $Force) {
    $answer = Read-Host 'Go ahead? (y/n)'
    if ($answer -notmatch '^(y|yes)$') { Write-Host 'Nothing was changed.'; exit 1 }
}

# ---------------------------------------------------------------------------------------------------------------------
# The data: the updated database aside, the backup restored in its place.

if ($shared) {
    # The app's own sessions ended, so none is left half way through the data as it's renamed; the other apps' stay open.
    Write-Host "Setting the updated data aside as $aside..."
    $leave = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid(); "
    Invoke-Sql "$leave ALTER SCHEMA $section RENAME TO `"$aside`"" -In $Database | Out-Null
    try {
        if ($backToEarlier) {
            # An empty section, so that version's next update moves the data in again, with what's saved until then.
            Invoke-Sql "CREATE SCHEMA $section" -In $Database | Out-Null
            Invoke-Sql "ALTER DATABASE `"$earlier`" RESET default_transaction_read_only" | Out-Null
            Invoke-Sql ("DO `$`$ BEGIN IF (SELECT shobj_description(oid, 'pg_database') LIKE 'Moved into %' FROM pg_database WHERE datname = '$earlier') " +
                "THEN COMMENT ON DATABASE `"$earlier`" IS NULL; END IF; END `$`$") | Out-Null
            # The API's reader, which the update let read the shared database's section alone, let read this one again,
            # with what's made in it from now on.
            $reader = if ($api) { $api.Reader }
            if ($reader -and (Invoke-Sql "SELECT count(*) FROM pg_roles WHERE rolname = '$reader'") -eq '1') {
                $held = @(Invoke-Sql "SELECT DISTINCT schemaname FROM pg_tables WHERE schemaname IN ('$section', 'public')" -In $earlier)
                Invoke-Sql ("ALTER DEFAULT PRIVILEGES GRANT USAGE ON SCHEMAS TO $reader; ALTER DEFAULT PRIVILEGES GRANT SELECT ON TABLES TO $reader") -In $earlier | Out-Null
                foreach ($schema in $held) {
                    Invoke-Sql "GRANT USAGE ON SCHEMA $schema TO $reader; GRANT SELECT ON ALL TABLES IN SCHEMA $schema TO $reader" -In $earlier | Out-Null
                }
            }
        }
        else {
            Write-Host 'Restoring the backup...'
            $restore = Invoke-Tool $pgRestore @('-h', $Server, '-p', "$Port", '-U', $User, '--no-password', '--no-owner', '--no-privileges',
                '--exit-on-error', '--single-transaction', '--dbname', $Database, $Backup)
            if ($restore.ExitCode -ne 0) { throw "pg_restore failed: $($restore.Output -join ' ')" }
        }
    }
    catch {
        Write-Host 'It failed: the updated data gets its place back.'
        # Closed to saves again, as the next try knows it by.
        if ($backToEarlier) { try { Invoke-Sql "ALTER DATABASE `"$earlier`" SET default_transaction_read_only = on" | Out-Null } catch { Write-Warning "$($_.Exception.Message)" } }
        Invoke-Sql "DROP SCHEMA IF EXISTS $section CASCADE; ALTER SCHEMA `"$aside`" RENAME TO $section" -In $Database | Out-Null
        throw
    }
}
else {
    Write-Host "Setting the updated data aside as $aside..."
    Close-Database $Database
    try {
        Invoke-Sql "ALTER DATABASE `"$Database`" RENAME TO `"$aside`"" | Out-Null
    }
    catch {
        Invoke-Sql "ALTER DATABASE `"$Database`" WITH ALLOW_CONNECTIONS true" | Out-Null
        throw
    }
    Invoke-Sql "ALTER DATABASE `"$aside`" WITH ALLOW_CONNECTIONS true" | Out-Null

    Write-Host 'Restoring the backup...'
    try {
        Invoke-Sql "CREATE DATABASE `"$Database`" TEMPLATE template0 ENCODING 'UTF8'" | Out-Null
        # As the app restores one: all or nothing, its objects the restoring role's own.
        $restore = Invoke-Tool $pgRestore @('-h', $Server, '-p', "$Port", '-U', $User, '--no-password', '--no-owner', '--no-privileges',
            '--exit-on-error', '--single-transaction', '--dbname', $Database, $Backup)
        if ($restore.ExitCode -ne 0) { throw "pg_restore failed: $($restore.Output -join ' ')" }
    }
    catch {
        Write-Host 'The restore failed: the updated data gets its name back.'
        if (Test-Database $Database) {
            Close-Database $Database
            Invoke-Sql "DROP DATABASE `"$Database`"" | Out-Null
        }
        Close-Database $aside
        Invoke-Sql "ALTER DATABASE `"$aside`" RENAME TO `"$Database`"" | Out-Null
        Invoke-Sql "ALTER DATABASE `"$Database`" WITH ALLOW_CONNECTIONS true" | Out-Null
        throw
    }
}
Write-Host "Restored. $appName's data is as it was on $($takenAt.ToString('MMMM d, yyyy \a\t h:mm tt'))."

# ---------------------------------------------------------------------------------------------------------------------
# The app.

# The database the older version opens: the one it had to itself, where the data is back there.
$updated = $Database
if ($backToEarlier) {
    $Database = $earlier
    if ($api) { Write-Host "A restore in the older version makes the database again: if its $($api.Title) can't read it after one, run that version's New-DatabaseReader.ps1." }
}

# The app's API isn't installed unless asked for, and an uninstall then an install doesn't carry it over as an update
# does: asked for again where its service was. Its settings in ProgramData outlive both, its key with them.
$hasApi = $api -and [bool](Get-Service -Name $api.Service -ErrorAction SilentlyContinue)
$apiSwitch = if (-not $api) { $null } elseif ($hasApi) { "--$($api.Switch)" } else { "--no-$($api.Switch)" }
$apiGone = "The older version has no $(if ($api) { $api.Title }) service, so the shop's other apps can't read from this PC until a newer version is installed again."

if ($Setup -or $Msi) {
    # Setup's install, uninstalled by setup's own copy (its entry in Apps & features), which takes the app's service with it.
    $entry = Get-ItemProperty -LiteralPath "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$appName" -ErrorAction SilentlyContinue
    if ($entry -and $entry.PSObject.Properties["${appName}Setup"]) {
        Write-Host "Uninstalling $appName $($entry.DisplayVersion)..."
        $cached = ($entry.QuietUninstallString -split '"')[1]
        $remove = Start-Process -FilePath $cached -ArgumentList '--uninstall', '--yes' -Wait -PassThru
        if ($remove.ExitCode -ne 0) { throw "Uninstalling $appName failed (setup's exit code $($remove.ExitCode)). The data is restored: uninstall it from Settings > Apps, then run $($Setup + $Msi)." }
    }
    # An MSI installed on its own, as versions before setup were.
    $installer = New-Object -ComObject WindowsInstaller.Installer
    foreach ($product in @($installer.RelatedProducts($about.MsiUpgradeCode))) {
        Write-Host "Uninstalling $appName ($product)..."
        $remove = Start-Process msiexec.exe -ArgumentList '/x', $product, '/passive', '/norestart' -Wait -PassThru
        if ($remove.ExitCode -notin 0, 3010) { throw "Uninstalling $appName failed (msiexec exit code $($remove.ExitCode)). The data is restored: uninstall it from Settings > Apps, then run $($Setup + $Msi)." }
    }
}
if ($Setup) {
    $given = @('--database', $Database, $apiSwitch, '--yes') | Where-Object { $_ }
    Write-Host "Installing $Setup..."
    $install = Start-Process -FilePath $Setup -ArgumentList $given -Wait -PassThru
    if ($install.ExitCode -notin 0, 3010) { throw "Installing $Setup failed (setup's exit code $($install.ExitCode)). The data is restored: run $Setup to install it." }
    Write-Host 'Installed.'
}
elseif ($Msi) {
    $features = if ($hasApi) { 'ADDLOCAL=ALL' } else { $null }
    Write-Host "Installing $Msi..."
    $install = Start-Process msiexec.exe -ArgumentList (@('/i', "`"$Msi`"", "DATABASENAME=$Database", $features, '/passive', '/norestart') | Where-Object { $_ }) -Wait -PassThru
    if ($install.ExitCode -notin 0, 3010) { throw "Installing $Msi failed (msiexec exit code $($install.ExitCode)). The data is restored: open $Msi to install it." }
    Write-Host 'Installed.'
    if ($hasApi -and -not (Get-Service -Name $api.Service -ErrorAction SilentlyContinue)) {
        Write-Warning $apiGone
    }
}
else {
    Write-Host ''
    Write-Host "Now install the older version, before anyone opens ${appName}: the newer one would update the data again."
    Write-Host "  Uninstall $appName from Settings > Apps, then run the older setup, in an administrator PowerShell, with"
    Write-Host "  --database $Database $(if ($api) { "$apiSwitch " })--yes."
    if ($hasApi) {
        Write-Host "  For a version from before setup, an MSI: msiexec /i <the older msi> DATABASENAME=$Database ADDLOCAL=ALL."
        Write-Host "  $apiGone"
    }
    else {
        Write-Host "  For a version from before setup, an MSI: msiexec /i <the older msi> DATABASENAME=$Database."
    }
    Write-Host "  An install by Install-$appName.ps1: run that script from a checkout of the older commit."
}

Write-Host ''
if ($shared) {
    Write-Host "The updated data is kept as the section $aside of the database $updated. Once it's no longer needed, drop it:"
    Write-Host "  & `"$psql`" -h $Server -U $User -d $updated -c 'DROP SCHEMA `"$aside`" CASCADE'"
}
else {
    Write-Host "The updated data is kept as the database $aside. Once it's no longer needed, drop it:"
    Write-Host "  & `"$psql`" -h $Server -U $User -d postgres -c 'DROP DATABASE `"$aside`"'"
}
