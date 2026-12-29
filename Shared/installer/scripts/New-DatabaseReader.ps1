<#
.SYNOPSIS
    Makes the PostgreSQL role the API reads the database as: one that can read the app's data and write none.

.DESCRIPTION
    Run it on the PC that holds the the app database, then set up the API's service with Setup-<Api>.ps1
    -ReadOnlyUser <role>_reader, as the same Windows user. It creates the role, or gives it a new password if it's
    there already, with a password of its own that's never shown, and puts that password in this user's
    %APPDATA%\postgresql\pgpass.conf, beside the app's own role's, where Setup-<Api>.ps1 copies it from to the
    service's own pgpass.conf, which only the administrators and the service can read. Running it again is safe: the role
    gets a new password, and pgpass.conf has it in place of the old one; run Setup-<Api>.ps1 again after it, or the
    service keeps signing in with the old one and answers 503.

    The role reads the app's section of its database and no other app's (the repository's docs/adr/0004): what's
    there, and whatever the app's own role makes in it from now on, a table an update adds and a restored backup's
    included. It has no right to write or change anything. A role made before the apps shared a database could read every
    database on the server: that's taken from it. The database has to be there: open the app once first, which makes it.

    It signs in as postgres to make the role, so postgres's password has to be in pgpass.conf as well.

.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\New-DatabaseReader.ps1 gives it.

.PARAMETER Role
    The role's name: lower-case letters, digits and underscores. Defaults to the app's, <role>_reader.

.PARAMETER Database
    The database it reads. Defaults to the one setup installed on this PC (HKLM\Software\<App>, DatabaseName), or
    else the one the app had to itself (its appsettings.json).

.PARAMETER AppRole
    The app's own role, which makes the tables. Defaults to the app's.

.PARAMETER Psql
    PostgreSQL's psql. Defaults to PostgreSQL 19's.
#>
[CmdletBinding()]
param(
    [string]$AppFile,
    [string]$Role,
    [string]$Database,
    [string]$AppRole,
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$Psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'
)

$ErrorActionPreference = 'Stop'

# What the app and its API are, for this script, which is every app's of the shop's that runs one as a Windows service
# (the repository's docs/adr/0003).
# Not a default in param(): Windows PowerShell hasn't worked $PSScriptRoot out there when it's run with -File.
if (-not $AppFile) { $AppFile = Join-Path $PSScriptRoot 'app.psd1' }
$about = Import-PowerShellDataFile -LiteralPath $AppFile
$appName, $api = $about.Name, $about.Api
if (-not $api) { throw "$appName runs no API." }
$title, $folder, $section = $api.Title, $api.Folder, $about.Section
if (-not $Database) {
    $installed = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName
    $Database = if ($installed) { $installed } else { $about.EarlierDatabase }
}
if (-not $Role) { $Role = $api.Reader }
if (-not $AppRole) { $AppRole = $about.Role }

if ($Role -cnotmatch '^[a-z_][a-z0-9_]*$') {
    throw "A role name here is lower-case letters, digits and underscores, and $Role isn't."
}
if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $AppRole -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
if (-not (Test-Path -LiteralPath $Psql)) {
    throw "psql wasn't found at $Psql. Pass -Psql with where it is."
}

# Hex, so pgpass.conf needs no escaping (it reserves : and \) and SQL no quoting.
$bytes = New-Object byte[] 24
$random = [Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $random.GetBytes($bytes)
}
finally {
    $random.Dispose()
}
$password = -join ($bytes | ForEach-Object { $_.ToString('x2') })

# Fed through standard input, so the password is on no command line another process could read; the server keeps only
# its SCRAM verifier. What psql prints comes back with the password masked, should an error quote the statement.
$sql = @"
\set ON_ERROR_STOP on
SELECT NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '$Role') AS missing \gset
\if :missing
CREATE ROLE $Role;
\endif
ALTER ROLE $Role WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '$password';
GRANT CONNECT ON DATABASE "$Database" TO $Role;
ALTER DEFAULT PRIVILEGES FOR ROLE "$AppRole" GRANT USAGE ON SCHEMAS TO $Role;
ALTER DEFAULT PRIVILEGES FOR ROLE "$AppRole" GRANT SELECT ON TABLES TO $Role;
DO `$`$
DECLARE held name;
BEGIN
    FOR held IN SELECT nspname FROM pg_namespace WHERE nspname IN ('$section', 'public') LOOP
        EXECUTE format('GRANT USAGE ON SCHEMA %I TO $Role', held);
        EXECUTE format('GRANT SELECT ON ALL TABLES IN SCHEMA %I TO $Role', held);
    END LOOP;
    IF pg_has_role('$Role', 'pg_read_all_data', 'MEMBER') THEN
        REVOKE pg_read_all_data FROM $Role;
    END IF;
END `$`$;
"@
$ErrorActionPreference = 'Continue'
$output = $sql | & $Psql --host $Server --port $Port --username postgres --dbname $Database --no-password --no-psqlrc --quiet --single-transaction --file - 2>&1 | Out-String
$exitCode = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
$output = $output.Replace($password, '<hidden>').Trim()
if ($output) {
    Write-Host $output
}
if ($exitCode -ne 0) {
    throw "psql couldn't make the role (exit code $exitCode). postgres's password has to be in pgpass.conf, and the database $Database there (open $appName once first)."
}

# This user's pgpass.conf: the role's line in place of any it had, the rest as they were.
$pgpass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'
$lines = @()
if (Test-Path -LiteralPath $pgpass) {
    $lines = @(Get-Content -LiteralPath $pgpass | Where-Object { ($_ -split ':')[3] -cne $Role })
}
else {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $pgpass) | Out-Null
}
$lines += "${Server}:${Port}:*:${Role}:$password"
[IO.File]::WriteAllLines($pgpass, [string[]]$lines, (New-Object Text.UTF8Encoding $false))

# Signs in as the role, with the password just kept, to check it is what it should be.
$ErrorActionPreference = 'Continue'
$check = (& $Psql --host $Server --port $Port --username $Role --dbname $Database --no-password --no-psqlrc --tuples-only --no-align `
    --command "SELECT count(*) > 0 AND bool_and(has_table_privilege(oid, 'SELECT') AND NOT has_table_privilege(oid, 'INSERT, UPDATE, DELETE, TRUNCATE')) FROM pg_class WHERE relkind = 'r' AND relnamespace = ANY (ARRAY[to_regnamespace('$section'), to_regnamespace('public')]::oid[])" 2>&1 |
    Out-String).Trim()
$ErrorActionPreference = 'Stop'
if ($check -ne 't') {
    throw "$Role was made but couldn't sign in as it, or isn't a reader alone: $check"
}

Write-Host "Made $Role, which reads $appName's data in $Database and writes none. Its password is in $pgpass."
Write-Host "Now set up the $title to read as it, which also copies the new password to it, in an administrator PowerShell:"
$scripts = if (Test-Path -LiteralPath (Join-Path $PSScriptRoot "Setup-$folder.ps1")) { $PSScriptRoot } else { Join-Path (Split-Path -Parent (Split-Path -Parent $AppFile)) 'scripts' }
Write-Host "  powershell -ExecutionPolicy Bypass -File `"$(Join-Path $scripts "Setup-$folder.ps1")`" -ReadOnlyUser $Role"
