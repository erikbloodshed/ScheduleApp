<#
.SYNOPSIS
    Sets PostgreSQL up for the app on a new PC: the app's role, this Windows user's password file, and, from a backup,
    the shop's data.

.DESCRIPTION
    Run it on the PC that will hold the app's database, once PostgreSQL 19 is installed (EDB's installer), as the
    Windows user who'll use the app. Setup (<App>-Setup.exe) does steps 1 and 2 itself for the Windows user who
    runs it, and puts this in Program Files\<App>\Scripts: this is for another Windows user of the PC, for a
    backup to restore onto a new PC, and for an install from before setup. It's safe to run again: what's there
    already is left as it is.

      1. As PostgreSQL's postgres superuser (from pgpass.conf, or psql asks for the password chosen when PostgreSQL was
         installed), it creates the app's login role, with a new random password and the right to create
         databases (CREATEDB: a restore and the weekly check of a backup make databases of their own), unless it's there.
         In tinapayan, the database the shop's apps share, it makes the app's section, which that role alone
         opens, and the database too where no app's setup has (the repository's docs/adr/0004).
      2. It puts the role's password in this Windows user's %APPDATA%\postgresql\pgpass.conf, which the app, psql,
         pg_dump and pg_restore read, so no setting holds it. A role made by an earlier run, or for another Windows user,
         keeps its password: this asks for it once, when this user's file has none, and checks it.
      3. With -Backup, it restores that backup as the app's database: a backup copied from the old PC, by Also Copy To or
         Copy To.... Only onto a PC where the app has no data yet; on one where it has, restore from the app's
         Settings > Database instead. A backup from when the app had a database to itself is restored as that one,
         and setup or the app then moves it into tinapayan. A backup from an earlier version of the app is brought up to date the first time
         the app opens, after a backup of its own. Without -Backup, the app makes the database, empty, the first time it
         opens, and asks for a password to set.

    Every other Windows user of the PC who uses the app runs it too, for their own password file. What the app
    runs as a Windows service, its API say, setup sets up itself.

.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\Setup-Database.ps1 gives it.

.PARAMETER Backup
    A the app backup to restore as the app's database.

.PARAMETER Database
    The app's database. Defaults to the one setup (or the MSI before it) installed on this PC (HKLM\Software\<App>,
    DatabaseName), or else the one it had to itself (its appsettings.json).

.PARAMETER Role
    The app's role. Defaults to the app's own.

.PARAMETER PgPassFile
    The password file the role's password goes in. Defaults to this Windows user's, %APPDATA%\postgresql\pgpass.conf.

.PARAMETER PostgresBin
    PostgreSQL's bin folder, with psql and pg_restore. Defaults to PostgreSQL 19's.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Setup-Database.ps1 -Backup E:\Backups\tinapayansms_20261124_000512_auto.backup
#>
[CmdletBinding()]
param(
    [string]$AppFile,
    [string]$Backup,
    [string]$Database,
    [string]$Role,
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$PgPassFile = (Join-Path $env:APPDATA 'postgresql\pgpass.conf'),
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin'
)

$ErrorActionPreference = 'Stop'

# What the app is, for this script, which is every app's of the shop's that setup installs (the repository's docs/adr/0003).
# Not a default in param(): Windows PowerShell hasn't worked $PSScriptRoot out there when it's run with -File.
if (-not $AppFile) { $AppFile = Join-Path $PSScriptRoot 'app.psd1' }
$about = Import-PowerShellDataFile -LiteralPath $AppFile
$appName, $appRole, $section = $about.Name, $about.Role, $about.Section
if (-not $Database) {
    $installed = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName
    $Database = if ($installed) { $installed } else { $about.EarlierDatabase }
}
if (-not $Role) { $Role = $appRole }

# Where the database is on another PC (setup's "uses another PC's"), nothing here holds the data.
$holder = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseServer -ErrorAction SilentlyContinue).DatabaseServer
# The installer from before setup wrote this PC here too, by name or as localhost.
if ($holder -in 'localhost', '127.0.0.1', '::1', '.', $env:COMPUTERNAME) { $holder = $null }
if ($holder -and $Server -eq 'localhost') {
    throw "$appName's database is on $holder, where setup made it. For another Windows user of this PC, open ${appName}: it asks for its account's password there."
}

if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $Role -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
$psql = Join-Path $PostgresBin 'psql.exe'
$pgRestore = Join-Path $PostgresBin 'pg_restore.exe'
foreach ($tool in $psql, $pgRestore) {
    if (-not (Test-Path -LiteralPath $tool)) { throw "$tool isn't there. Install PostgreSQL 19, or pass -PostgresBin with its bin folder." }
}
if ($Backup) { $Backup = (Resolve-Path -LiteralPath $Backup).Path }
$PgPassFile = [IO.Path]::GetFullPath($PgPassFile)

# A command line tool run with what it writes kept: Windows PowerShell turns a native tool's error output into errors.
# As the app's role, the tools read -PgPassFile (PGPASSFILE); as postgres, the user's own password file, or psql asks.
function Invoke-Tool([string]$File, [string[]]$Arguments, [switch]$AsRole) {
    $previous = $ErrorActionPreference
    $previousFile = $env:PGPASSFILE
    $ErrorActionPreference = 'Continue'
    try {
        if ($AsRole) { $env:PGPASSFILE = $PgPassFile }
        $output = @(& $File @Arguments 2>&1 | ForEach-Object { "$_" })
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
        $env:PGPASSFILE = $previousFile
    }
    [pscustomobject]@{ ExitCode = $exitCode; Output = $output }
}

# The SQL goes in through standard input, as a role's password is in it: any program here can read another's command line.
function Invoke-AsPostgres([string]$Sql, [string]$In = 'postgres') {
    # Not through Invoke-Tool: psql may need to ask for postgres's password, on this console.
    $result = $Sql | & $psql -h $Server -p $Port -U postgres -d $In -v ON_ERROR_STOP=1 -q -At -f -
    if ($LASTEXITCODE -ne 0) { throw "psql as postgres failed (exit code $LASTEXITCODE)." }
    $result
}

function Invoke-AsRole([string]$Sql, [string]$In = 'postgres') {
    $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', $Role, '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-c', $Sql) -AsRole
    if ($run.ExitCode -ne 0) { throw "psql as $Role failed: $($run.Output -join ' ')" }
    $run.Output
}

# The role's line in the password file, in place of any other for the same server, port and role; every other line kept.
function Set-PasswordLine([string]$Password) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $PgPassFile) | Out-Null
    $existing = if (Test-Path -LiteralPath $PgPassFile) { @(Get-Content -LiteralPath $PgPassFile) } else { @() }
    $kept = @($existing | Where-Object { $_ -notmatch "^$([regex]::Escape($Server)):$($Port):\*:$([regex]::Escape($Role)):" })
    Set-Content -LiteralPath $PgPassFile -Value ($kept + "${Server}:${Port}:*:${Role}:$Password") -Encoding ascii
}

function Test-PasswordLine {
    (Test-Path -LiteralPath $PgPassFile) -and
        [bool](Get-Content -LiteralPath $PgPassFile | Where-Object { $_ -match "^($([regex]::Escape($Server))|\*):($Port|\*):\*:$([regex]::Escape($Role)):" })
}

# ---------------------------------------------------------------------------------------------------------------------
# The role, and this user's password for it.

if ((Invoke-AsPostgres "SELECT count(*) FROM pg_roles WHERE rolname = '$Role'") -eq '1') {
    Write-Host "The role $Role is there already: its password stays as it is."
    if (-not (Test-PasswordLine)) {
        $secure = Read-Host "Type $Role's password (it's in pgpass.conf of the Windows user who first ran this)" -AsSecureString
        $typed = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
        if ($typed -match '[:\\]') { throw 'A password with : or \ in it needs escaping in pgpass.conf: add its line by hand.' }
        Set-PasswordLine $typed
        Write-Host "Put it in $PgPassFile."
    }
}
else {
    # Letters and digits only, so it needs no quoting in SQL or in pgpass.conf. Create().GetBytes, which Windows
    # PowerShell's .NET Framework has.
    $chars = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $bytes = [byte[]]::new(32)
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    $password = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })

    Invoke-AsPostgres "CREATE ROLE $Role LOGIN CREATEDB PASSWORD '$password'" | Out-Null
    Set-PasswordLine $password
    Write-Host "Created the role $Role, and put its password in $PgPassFile."
}

# The database the shop's apps share, and this app's section of it, as setup makes them: postgres's, as whichever app's role
# made it would own the others' place. A database of the app's own it makes itself, as it opens.
$shared = $Database -eq 'tinapayan'
$earlier = $about.EarlierDatabase
if ($shared) {
    if ((Invoke-AsPostgres "SELECT count(*) FROM pg_database WHERE datname = '$Database'") -ne '1') {
        Invoke-AsPostgres "CREATE DATABASE `"$Database`" TEMPLATE template0 ENCODING 'UTF8'" | Out-Null
        Invoke-AsPostgres "REVOKE ALL ON DATABASE `"$Database`" FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC;" -In $Database | Out-Null
        Write-Host "Made the database $Database, for the shop's apps."
    }
    Invoke-AsPostgres "SET client_min_messages = warning; GRANT CONNECT, CREATE, TEMPORARY ON DATABASE `"$Database`" TO `"$Role`"; CREATE SCHEMA IF NOT EXISTS $section AUTHORIZATION `"$Role`";" -In $Database | Out-Null
}

# The password file's line works: the app will get in as this user.
try {
    Invoke-AsRole 'SELECT 1' | Out-Null
}
catch {
    throw "$Role couldn't sign in to PostgreSQL with the password in $PgPassFile. Put the right one in its line, then run this again. ($($_.Exception.Message))"
}
Write-Host "$Role signs in to PostgreSQL with the password in $PgPassFile."

# ---------------------------------------------------------------------------------------------------------------------
# The data, from a backup.

if ($Backup) {
    # A file pg_restore can't read is refused before anything is made, as the app refuses it.
    $listing = Invoke-Tool $pgRestore @('--list', $Backup)
    if ($listing.ExitCode -ne 0 -or -not ($listing.Output -match 'dbname:')) {
        throw "$Backup isn't a backup of a whole database, so nothing was restored."
    }

    # Into the shared database goes a backup of the app's section. One from before it had one goes back as the database it's
    # of, and is moved in from there.
    $isSection = [bool]($listing.Output -match "\sSCHEMA - $section ")
    $into = if ($shared -and -not $isSection) { $earlier } else { $Database }
    $held = if ($shared) { Invoke-AsRole "SELECT count(*) FROM pg_tables WHERE schemaname = '$section'" -In $Database } else { '0' }
    if ($held -ne '0' -or ($into -ne 'tinapayan' -and (Invoke-AsRole "SELECT count(*) FROM pg_database WHERE datname = '$into'") -eq '1')) {
        throw "$appName's data is in the database $(if ($held -ne '0') { $Database } else { $into }) already, so the backup wasn't restored. To replace it, open $appName and use Restore from File... in Settings > Database, which takes a safety backup first."
    }

    Write-Host "Restoring $Backup as $into..."
    # The section is made by the backup, all or nothing, so an empty one gives way to it.
    if ($into -eq 'tinapayan') { Invoke-AsRole "DROP SCHEMA IF EXISTS $section" -In $into | Out-Null }
    else { Invoke-AsRole "CREATE DATABASE `"$into`" TEMPLATE template0 ENCODING 'UTF8'" | Out-Null }
    # As the app restores one: all or nothing, its objects the role's own, whoever owned them where it was taken.
    $restore = Invoke-Tool $pgRestore @('-h', $Server, '-p', "$Port", '-U', $Role, '--no-password', '--no-owner', '--no-privileges',
        '--exit-on-error', '--single-transaction', '--dbname', $into, $Backup) -AsRole
    if ($restore.ExitCode -ne 0) {
        if ($into -eq 'tinapayan') { Invoke-AsRole "CREATE SCHEMA IF NOT EXISTS $section" -In $into | Out-Null }
        else { Invoke-AsRole "DROP DATABASE IF EXISTS `"$into`"" | Out-Null }
        throw "The backup couldn't be restored, so nothing of it was left: $($restore.Output -join ' ')"
    }
    if ($into -ne $Database) { Write-Host "Restored. $appName moves it into $Database the first time it opens, after a backup of its own." }
    else { Write-Host "Restored. The first time $appName opens, it brings the data up to its version if the backup is from an earlier one." }
}

Write-Host ''
Write-Host "PostgreSQL is ready for $appName's database $Database. Open the app (running its setup first if it isn't installed, with the database $Database)."
if (-not $Backup) {
    Write-Host 'It makes its database, empty, the first time it opens, and asks for a password to set.'
}
