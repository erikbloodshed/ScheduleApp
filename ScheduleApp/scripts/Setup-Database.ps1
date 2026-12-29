<#
.SYNOPSIS
    Makes ScheduleApp's role in PostgreSQL 19, and puts its password in a password file.

.DESCRIPTION
    A developer runs it once for their own Windows user; setup (docs/adr/0026) runs it for the service, in Windows
    PowerShell. It's safe to run again: a role that's there already keeps its password.

      1. As the postgres superuser, it creates the login role scheduleapp, with a new random password and the right to
         create databases (ScheduleApp Server makes its own the first time it starts, and the tests make theirs).
      2. It puts that password in the password file, which Npgsql, psql and pg_dump read, so no setting holds it.
      3. It signs in as the role, to know that it works.

    psql asks for the postgres password unless it's given, or this user's pgpass.conf or -PostgresPassFile has it.

.PARAMETER PgPassFile
    The password file the role's password goes in. Defaults to this Windows user's, %APPDATA%\postgresql\pgpass.conf.

.PARAMETER PostgresPassFile
    A password file with the postgres password, such as the one a setup of the shop's apps keeps for this PC's administrators.

.PARAMETER RolePassword
    The role's password, when the role is there already and the password file hasn't got it. Asked for when it isn't given.

.PARAMETER ResetUnknownRolePassword
    Gives a role that's there already a new password when no password file here has its own, rather than asking for it.
    Whoever had the old one needs the new one, which this says.

.PARAMETER NonInteractive
    Asks nothing: a password it needs and wasn't given stops it, saying which.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[a-z_][a-z0-9_]*$')][string]$Role = 'scheduleapp',
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$PgPassFile = (Join-Path $env:APPDATA 'postgresql\pgpass.conf'),
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [string]$PostgresPassword,
    [string]$PostgresPassFile,
    [string]$RolePassword,
    [switch]$ResetUnknownRolePassword,
    [switch]$NonInteractive
)

$ErrorActionPreference = 'Stop'
$psql = Join-Path $PostgresBin 'psql.exe'
if (-not (Test-Path -LiteralPath $psql)) { throw "$psql isn't there. Install PostgreSQL 19, or name its bin folder with -PostgresBin." }

# psql's answer, or why it failed, in its own words. Windows PowerShell takes what a program writes to its error output
# for errors of the script's, so those stop nothing here. The SQL goes in through standard input, as a password is in it:
# any program here can read another's command line.
function Invoke-Psql([string]$User, [string]$Sql, [string]$PassFile, [string]$Password, [switch]$MayAsk) {
    $previous = $ErrorActionPreference, $env:PGPASSFILE, $env:PGPASSWORD
    $ErrorActionPreference = 'Continue'
    try {
        if ($PassFile) { $env:PGPASSFILE = $PassFile }
        if ($Password) { $env:PGPASSWORD = $Password }
        $arguments = '-h', $Server, '-p', $Port, '-U', $User, '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-q', '-At', '-f', '-'
        # psql asks for a password on the console itself, so its error output is left alone.
        $said = @(if ($MayAsk) { $Sql | & $psql @arguments } else { $Sql | & $psql --no-password @arguments 2>&1 | ForEach-Object { "$_" } })
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference, $env:PGPASSFILE, $env:PGPASSWORD = $previous }
    if ($code) { throw "psql as $User failed ($code): $($said -join ' ')" }
    $said
}

function Invoke-AsPostgres([string]$Sql) {
    $given = [bool]($PostgresPassword -or $PostgresPassFile -or $NonInteractive)
    Invoke-Psql postgres $Sql $PostgresPassFile $PostgresPassword -MayAsk:(-not $given)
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

# Letters and digits alone, which need no quoting in SQL or in the file. A byte past the last whole run of the characters
# is passed over, so each comes as often as the others.
function New-Password {
    $characters = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] 256
    $password = ''
    try {
        while ($password.Length -lt 32) {
            $random.GetBytes($bytes)
            $usable = $bytes | Where-Object { $_ -lt 256 - 256 % $characters.Length }
            $password += -join ($usable | ForEach-Object { $characters[$_ % $characters.Length] })
        }
    }
    finally { $random.Dispose() }
    $password.Substring(0, 32)
}

if ((Invoke-AsPostgres "SELECT count(*) FROM pg_roles WHERE rolname = '$Role'") -eq '1') {
    Write-Host "The role $Role is there already."
    if (-not $RolePassword -and -not (Get-PasswordIn $PgPassFile)) {
        # This user's own file has it on a developer's PC.
        $RolePassword = Get-PasswordIn (Join-Path $env:APPDATA 'postgresql\pgpass.conf')
        if (-not $RolePassword -and $ResetUnknownRolePassword) {
            $RolePassword = New-Password
            Invoke-AsPostgres "ALTER ROLE $Role PASSWORD '$RolePassword'" | Out-Null
            Write-Host "No password file here had ${Role}'s password, so it was given a new one. A developer's tools that had the old one need this one."
        }
        elseif (-not $RolePassword -and $NonInteractive) {
            throw "${Role}'s password isn't in ${PgPassFile}: give it with -RolePassword, or a new one with -ResetUnknownRolePassword."
        }
        elseif (-not $RolePassword) {
            $typed = Read-Host "${Role}'s password (it's in pgpass.conf of the Windows user who made it)" -AsSecureString
            $RolePassword = (New-Object Net.NetworkCredential '', $typed).Password
        }
    }
    if ($RolePassword) { Set-PasswordLine $RolePassword }
}
else {
    $password = New-Password
    Invoke-AsPostgres "CREATE ROLE $Role LOGIN CREATEDB PASSWORD '$password'" | Out-Null
    Set-PasswordLine $password
    Write-Host "Made the role $Role."
}

try { Invoke-Psql $Role 'SELECT 1' $PgPassFile | Out-Null }
catch { throw "$Role couldn't sign in to PostgreSQL with the password in $PgPassFile. Put the right one in its line, then run this again. ($($_.Exception.Message))" }
Write-Host "$Role signs in to PostgreSQL with the password in $PgPassFile."
