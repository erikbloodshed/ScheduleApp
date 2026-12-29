<#
.SYNOPSIS
    Makes ScheduleApp's role in PostgreSQL 19, and puts its password in a password file.

.DESCRIPTION
    A developer runs it once for their own Windows user; Setup-Server.ps1 runs it for the service. It's safe to run again:
    a role that's there already keeps its password.

      1. As the postgres superuser, it creates the login role scheduleapp, with a new random password and the right to
         create databases (ScheduleApp Server makes its own the first time it starts, and the tests make theirs).
      2. It puts that password in the password file, which Npgsql, psql and pg_dump read, so no setting holds it.
      3. It signs in as the role, to know that it works.

    psql asks for the postgres password unless it's given, or this user's pgpass.conf has it.

.PARAMETER PgPassFile
    The password file the role's password goes in. Defaults to this Windows user's, %APPDATA%\postgresql\pgpass.conf.

.PARAMETER RolePassword
    The role's password, when the role is there already and the password file hasn't got it. Asked for when it isn't given.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[a-z_][a-z0-9_]*$')][string]$Role = 'scheduleapp',
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$PgPassFile = (Join-Path $env:APPDATA 'postgresql\pgpass.conf'),
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [string]$PostgresPassword,
    [string]$RolePassword
)

$ErrorActionPreference = 'Stop'
$psql = Join-Path $PostgresBin 'psql.exe'
if (-not (Test-Path -LiteralPath $psql)) { throw "$psql isn't there. Install PostgreSQL 19, or name its bin folder with -PostgresBin." }

# The SQL goes in through standard input, as a password is in it: any program here can read another's command line.
function Invoke-AsPostgres([string]$Sql) {
    $previous = $env:PGPASSWORD
    try {
        if ($PostgresPassword) { $env:PGPASSWORD = $PostgresPassword }
        $answer = $Sql | & $psql -h $Server -p $Port -U postgres -d postgres -v ON_ERROR_STOP=1 -q -At -f -
        if ($LASTEXITCODE) { throw "psql as postgres failed ($LASTEXITCODE)." }
        return $answer
    }
    finally { $env:PGPASSWORD = $previous }
}

$line = "^($([regex]::Escape($Server))|\*):($Port|\*):\*:$([regex]::Escape($Role)):"

# The role's line in the password file, in place of an earlier one; every other line is kept.
function Set-PasswordLine([string]$Password) {
    if ($Password -match '[:\\]') { throw "A password with : or \ in it needs escaping: add ${Role}'s line to $PgPassFile by hand." }
    New-Item -ItemType Directory -Force (Split-Path -Parent $PgPassFile) | Out-Null
    $kept = @(if (Test-Path -LiteralPath $PgPassFile) { Get-Content -LiteralPath $PgPassFile | Where-Object { $_ -notmatch $line } })
    Set-Content -LiteralPath $PgPassFile -Value ($kept + "${Server}:${Port}:*:${Role}:$Password") -Encoding ascii
}

function Get-PasswordIn([string]$File) {
    if (Test-Path -LiteralPath $File) {
        Get-Content -LiteralPath $File | Where-Object { $_ -match $line } | ForEach-Object { $_ -replace $line } | Select-Object -First 1
    }
}

if ((Invoke-AsPostgres "SELECT count(*) FROM pg_roles WHERE rolname = '$Role'") -eq '1') {
    Write-Host "The role $Role is there already."
    if (-not $RolePassword -and -not (Get-PasswordIn $PgPassFile)) {
        # This user's own file has it on a developer's PC.
        $RolePassword = Get-PasswordIn (Join-Path $env:APPDATA 'postgresql\pgpass.conf')
        if (-not $RolePassword) {
            $RolePassword = Read-Host "${Role}'s password (it's in pgpass.conf of the Windows user who made it)" -AsSecureString | ConvertFrom-SecureString -AsPlainText
        }
    }
    if ($RolePassword) { Set-PasswordLine $RolePassword }
}
else {
    # Letters and digits alone, which need no quoting in SQL or in the file.
    $characters = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $password = -join (1..32 | ForEach-Object { $characters[[Security.Cryptography.RandomNumberGenerator]::GetInt32($characters.Length)] })
    Invoke-AsPostgres "CREATE ROLE $Role LOGIN CREATEDB PASSWORD '$password'" | Out-Null
    Set-PasswordLine $password
    Write-Host "Made the role $Role."
}

$previousFile = $env:PGPASSFILE
try {
    $env:PGPASSFILE = $PgPassFile
    & $psql -h $Server -p $Port -U $Role -d postgres --no-password -q -At -c 'SELECT 1' | Out-Null
    if ($LASTEXITCODE) { throw "$Role couldn't sign in to PostgreSQL with the password in $PgPassFile. Put the right one in its line, then run this again." }
}
finally { $env:PGPASSFILE = $previousFile }
Write-Host "$Role signs in to PostgreSQL with the password in $PgPassFile."
