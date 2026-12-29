<#
.SYNOPSIS
    Removes the app from this PC with everything it keeps: the app, its database, that database's backups, its
    service's settings and every Windows user's view state and log. Run it in an administrator PowerShell. Nothing of it can
    be brought back afterwards but from a backup kept somewhere else.

.DESCRIPTION
    For a trial install that's done with, or a PC that's leaving the shop. An uninstall alone keeps all of the data, so
    nothing is lost by updating or reinstalling; this is the one way that deletes it. After it lists what it would delete
    and you type the database's name to agree (or -Force), it:

    - uninstalls the app, the service it runs (its API, say) with it: by setup's own copy, as Apps & features would, or for an
      install from before setup, the MSI's, found by its upgrade code. This script is one of the files it removes from
      Program Files\<App>\Scripts: PowerShell has read it already, so it carries on;
    - drops the database, and the copies a restore, a backup's weekly proof, Undo-Update.ps1 or setup can leave beside
      it (<name>_<section>_restoring, <name>_replaced, <name>_<section>_proving, <name>_before_undo_<date>_<time>,
      <name>_setup_<date>_<time>), after closing it as a restore does. Of tinapayan, the database the shop's apps share
      (the repository's docs/adr/0004), it drops the app's section alone, and what's beside it
      (<section>_before_undo_<date>_<time>), and the database the app had to itself before, if its data was
      moved from there and it was kept read-only: the other apps' data, and the shared database itself, stay;
    - deletes that database's backups from %ProgramData%\<App>\Backups (<name>_<date>_<time>_<kind>.backup, or
      tinapayan_<section>_<date>_<time>_<kind>.backup, and a .partial one): another database's, such as a developer's on the same PC, stay;
    - deletes its API's settings, key and log (in %ProgramData%\<App>), where it has one, setup's logs
      (%ProgramData%\<App>\Setup), and HKLM\Software\<App> if the uninstall left it;
    - deletes each Windows user's %LocalAppData%\<App>\Maui (the lists' view state, the log, the web view's folder).

    It leaves PostgreSQL's roles (the app's, <role>_reader) and each user's pgpass.conf, which another database
    of the app can use, the postgres password setup keeps for this PC's administrators (%ProgramData%\<App>\
    Postgres), which stays with PostgreSQL, and the copies of backups in an Also Copy To folder, which can be anywhere.

.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\Remove-<App>.ps1 gives it.

.PARAMETER Database
    The database to delete, named in full: there's no default, so a database isn't deleted by leaving a name out. Without
    it, the script says which one this PC's the app was installed with.

.PARAMETER User
    The role that owns the database, the app's own. Its password is in this user's pgpass.conf.

.PARAMETER Force
    Delete without asking.
#>
[CmdletBinding()]
param(
    [string]$AppFile,
    [string]$Database,
    [string]$User,
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$BackupsFolder,
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# What the app is, for this script, which is every app's of the shop's that setup installs (the repository's docs/adr/0003).
# Not a default in param(): Windows PowerShell hasn't worked $PSScriptRoot out there when it's run with -File.
if (-not $AppFile) { $AppFile = Join-Path $PSScriptRoot 'app.psd1' }
$about = Import-PowerShellDataFile -LiteralPath $AppFile
$appName, $appRole, $section = $about.Name, $about.Role, $about.Section
$api, $earlierDatabase = $about.Api, $about.EarlierDatabase
if (-not $User) { $User = $appRole }
if (-not $BackupsFolder) { $BackupsFolder = Join-Path $env:ProgramData "$appName\Backups" }

$setupEntryKey = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$appName"
$setupData = Join-Path $env:ProgramData "$appName\Setup"
$registryKey = "HKLM:\Software\$appName"
$apiData = if ($api) { Join-Path $env:ProgramData "$appName\$($api.Folder)" }

# Where the database is on another PC (setup's "uses another PC's"), nothing here holds the data.
$holder = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseServer -ErrorAction SilentlyContinue).DatabaseServer
# The installer from before setup wrote this PC here too, by name or as localhost.
if ($holder -in 'localhost', '127.0.0.1', '::1', '.', $env:COMPUTERNAME) { $holder = $null }
if ($holder -and $Server -eq 'localhost') {
    throw "$appName's database is on ${holder}: to delete the data, run this there. To take the app off this PC, uninstall it in Settings > Apps."
}

$installedName = (Get-ItemProperty -LiteralPath $registryKey -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName
if (-not $Database) {
    $hint = if ($installedName) { " This PC's $appName was installed with the database $installedName." } else { '' }
    throw "Name the database to delete with -Database.$hint"
}
if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $User -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
# The app installed here uses another database: uninstalling it and deleting its API's settings would take what
# goes with that one, so this stops. With the app uninstalled, there's no name to compare, and any database can go.
if ($installedName -and $installedName -cne $Database) {
    throw "This PC's $appName uses the database $installedName, not $Database. To remove it, run this with -Database $installedName; to delete $Database by itself, uninstall $appName first."
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "Removing $appName needs an administrator: open PowerShell as an administrator and run this again."
}

$psql = Join-Path $PostgresBin 'psql.exe'
if (-not (Test-Path -LiteralPath $psql)) { throw "$psql isn't there. Pass -PostgresBin with PostgreSQL 19's bin folder." }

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

# A statement on the server's maintenance database (postgres), as the app's role. --no-password, so a missing pgpass.conf
# line fails at once rather than waiting at a prompt.
function Invoke-Sql([string]$Sql, [string]$In = 'postgres') {
    $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', $User, '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-c', $Sql)
    if ($run.ExitCode -ne 0) { throw "psql failed: $($run.Output -join ' ')" }
    $run.Output
}

# Everyone out of the database, kept out, as Undo-Update.ps1 and the app's restore do: the app's role's own connections
# ended, another role's (its API's reader) waited for, for up to 30 seconds.
function Close-Database([string]$Name) {
    Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS false" | Out-Null
    $giveUpAt = (Get-Date).AddSeconds(30)
    while ($true) {
        $left = (Invoke-Sql ("SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user) FROM pg_stat_activity " +
            "WHERE datname = '$Name' AND pid <> pg_backend_pid() AND backend_type = 'client backend'")) -split '\|' | Select-Object -First 1
        if ($left -eq '0') { return }
        if ((Get-Date) -gt $giveUpAt) {
            Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS true" | Out-Null
            throw "Something else kept using $Name, so it wasn't dropped. Close it ($(if ($api) { "the $($api.Title), " })pgAdmin, $appName on another PC), then run this again."
        }
        Start-Sleep -Milliseconds 500
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# What there is to delete.

$installer = New-Object -ComObject WindowsInstaller.Installer
$products = @($installer.RelatedProducts($about.MsiUpgradeCode))
# Setup's install: its entry in Apps & features, which setup marks as its own.
$setupEntry = Get-ItemProperty -LiteralPath $setupEntryKey -ErrorAction SilentlyContinue
if (-not ($setupEntry -and $setupEntry.PSObject.Properties["${appName}Setup"])) { $setupEntry = $null }

# In the database the shop's apps share, what goes is this app's section of it, and the database its data was moved from.
$shared = $Database -eq 'tinapayan'
$sections = @()
$left = @()
$beside = "((_$section)?_restoring|_replaced|(_$section)?_proving|_(before_undo|setup)_[0-9]{8}_[0-9]{6})"
if ($shared) {
    $databases = @(Invoke-Sql "SELECT datname FROM pg_database WHERE datname ~ '^tinapayan_${section}_(restoring|proving)$' ORDER BY datname" | Where-Object { $_ })
    # The database the data was moved from and the copies beside it, unless it's one somebody still saves in.
    $earlier = @(Invoke-Sql "SELECT datname FROM pg_database WHERE datname = '$earlierDatabase' OR datname ~ '^${earlierDatabase}$beside$' ORDER BY datname" | Where-Object { $_ })
    $inUse = (Invoke-Sql ("SELECT count(*) FROM pg_database d WHERE datname = '$earlierDatabase' AND NOT EXISTS " +
        "(SELECT FROM pg_db_role_setting WHERE setdatabase = d.oid AND setrole = 0 AND 'default_transaction_read_only=on' = ANY (setconfig))")) -eq '1'
    if ($inUse) { $left = $earlier } else { $databases += $earlier }
    if ((Invoke-Sql "SELECT count(*) FROM pg_database WHERE datname = '$Database'") -eq '1') {
        $sections = @(Invoke-Sql "SELECT nspname FROM pg_namespace WHERE nspname ~ '^$section(_restoring|_replaced|_undone|_before_undo_[0-9]{8}_[0-9]{6})?$' ORDER BY nspname" -In $Database | Where-Object { $_ })
    }
}
else {
    $databases = @(Invoke-Sql "SELECT datname FROM pg_database WHERE datname = '$Database' OR datname ~ '^$Database$beside$' ORDER BY datname" | Where-Object { $_ })

    # Another app's section of the database (the repository's docs/adr/0002) would go with it.
    if ($databases -contains $Database) {
        $others = @(Invoke-Sql "SELECT nspname FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public', '$section', '${section}_restoring') ORDER BY nspname" -In $Database | Where-Object { $_ })
        if ($others) { throw "$Database holds other apps' data too ($($others -join ', ')), so nothing was deleted." }
    }
}

# BackupRules' names: <database>_<yyyyMMdd>_<HHmmss>_<kind>.backup, and .partial while one is written. Matched in full, so
# tinapayansms's never takes tinapayansms_shop's. The shared database's are named after the app's section too.
$named = if ($shared) { @("tinapayan_$section") + @($databases | Where-Object { $_ -eq $earlierDatabase }) } else { @($Database) }
$backupPattern = '^(' + (($named | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')_\d{8}_\d{6}_[a-z-]+\.backup(\.partial)?$'
$backups = @(if (Test-Path -LiteralPath $BackupsFolder) {
    Get-ChildItem -LiteralPath $BackupsFolder -File | Where-Object { $_.Name -cmatch $backupPattern }
})

# Each Windows user's folder of the app's, from the profiles Windows knows.
$profiles = @(Get-CimInstance Win32_UserProfile | Where-Object { -not $_.Special -and $_.LocalPath } | ForEach-Object { $_.LocalPath })
$viewStates = @($profiles | ForEach-Object { Join-Path $_ "AppData\Local\$appName\Maui" } | Where-Object { Test-Path -LiteralPath $_ })

Write-Host 'This deletes, for good:'
if ($setupEntry) { Write-Host "  $appName $($setupEntry.DisplayVersion), installed by setup$(if ($api) { ", and its $($api.Title) service if it has one" })" }
if ($products) { Write-Host "  $appName, installed by its MSI ($($products.Count) product)$(if ($api) { ", and its $($api.Title) service if it has one" })" }
$sections | ForEach-Object { Write-Host "  $appName's section $_ of the database $Database, and not the other apps'" }
if ($databases) { $databases | ForEach-Object { Write-Host "  the database $_" } } elseif (-not $sections) { Write-Host "  (no database named $Database, or beside it, on $Server)" }
Write-Host "  $($backups.Count) backup(s) of $($named -join ' and ') in $BackupsFolder"
if ($apiData -and (Test-Path -LiteralPath $apiData)) { Write-Host "  the $($api.Title)'s key, settings and log, $apiData" }
if (Test-Path -LiteralPath $setupData) { Write-Host "  setup's logs, $setupData" }
$viewStates | ForEach-Object { Write-Host "  $_" }
if ($left) { Write-Host "Not the database$(if ($left.Count -gt 1) { 's' }) $($left -join ', '), which is still saved in: run this with -Database $earlierDatabase to delete that data too." }
Write-Host 'Not PostgreSQL''s roles, nor each user''s pgpass.conf, nor copies in an Also Copy To folder.'

if (-not $Force) {
    $typed = Read-Host "Type the database's name, $Database, to delete all of this"
    if ($typed -cne $Database) {
        Write-Host 'Nothing was deleted.'
        return
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# The app first, so nothing on this PC opens the database while it goes.

if ($setupEntry) {
    Write-Host "Uninstalling $appName $($setupEntry.DisplayVersion)..."
    $cached = ($setupEntry.QuietUninstallString -split '"')[1]
    $remove = Start-Process -FilePath $cached -ArgumentList '--uninstall', '--yes' -Wait -PassThru
    if ($remove.ExitCode -ne 0) {
        throw "Uninstalling $appName failed (setup's exit code $($remove.ExitCode)), so nothing else was deleted. Close the app, then run this again."
    }
}

foreach ($product in $products) {
    Write-Host "Uninstalling $appName ($product)..."
    $remove = Start-Process msiexec.exe -ArgumentList '/x', $product, '/passive', '/norestart' -Wait -PassThru
    if ($remove.ExitCode -notin 0, 3010) {
        throw "Uninstalling $appName failed (msiexec exit code $($remove.ExitCode)), so nothing else was deleted. Close the app, then run this again."
    }
}

if ($sections) {
    # The app's own sessions ended; another role's (its API's reader) are out of it within seconds, and the drop waits.
    Write-Host "Dropping $appName's section of $Database..."
    $leave = 'SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid();'
    Invoke-Sql "$leave DROP SCHEMA $($sections -join ', ') CASCADE" -In $Database | Out-Null
}

foreach ($name in $databases) {
    Write-Host "Dropping $name..."
    Close-Database $name
    Invoke-Sql "DROP DATABASE `"$name`"" | Out-Null
}

$backups | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
if ($backups) { Write-Host "Deleted $($backups.Count) backup(s)." }
if ((Test-Path -LiteralPath $BackupsFolder) -and -not (Get-ChildItem -LiteralPath $BackupsFolder -Force)) {
    Remove-Item -LiteralPath $BackupsFolder -Force
}

if ($apiData -and (Test-Path -LiteralPath $apiData)) {
    Remove-Item -LiteralPath $apiData -Recurse -Force
    Write-Host "Deleted $apiData."
}
if (Test-Path -LiteralPath $setupData) {
    Remove-Item -LiteralPath $setupData -Recurse -Force
    Write-Host "Deleted $setupData."
}
$shared = Join-Path $env:ProgramData $appName
if ((Test-Path -LiteralPath $shared) -and -not (Get-ChildItem -LiteralPath $shared -Force)) {
    Remove-Item -LiteralPath $shared -Force
}
# The postgres password setup keeps stays with PostgreSQL: in %ProgramData%\Tinapayan\Postgres, the shop's apps' one place,
# or, from a setup before 2026-12-12, in %ProgramData%\the app\Postgres, and then so does the value in this key
# that says it's kept: the next setup on this PC asks for it no more than this one did.
if (Test-Path -LiteralPath $registryKey) {
    if ((Get-ItemProperty -LiteralPath $registryKey).PSObject.Properties['PostgresPasswordKept']) {
        Get-Item -LiteralPath $registryKey | Select-Object -ExpandProperty Property | Where-Object { $_ -ne 'PostgresPasswordKept' } |
            ForEach-Object { Remove-ItemProperty -LiteralPath $registryKey -Name $_ }
    }
    else {
        Remove-Item -LiteralPath $registryKey -Recurse -Force
    }
}

foreach ($folder in $viewStates) {
    Remove-Item -LiteralPath $folder -Recurse -Force
    $parent = Split-Path -Parent $folder
    if (-not (Get-ChildItem -LiteralPath $parent -Force)) { Remove-Item -LiteralPath $parent -Force }
    Write-Host "Deleted $folder."
}

Write-Host ''
Write-Host "$appName and its data are gone from this PC$(if ($left) { ", but for $($left -join ', ')" })."
