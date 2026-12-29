<#
.SYNOPSIS
    Installs or updates ScheduleApp Server on the PC that holds PostgreSQL 19, as a Windows service.

.DESCRIPTION
    Run it in an administrator PowerShell 7, from this repository, on the PC with PostgreSQL 19 (docs/plan/server.md). It's
    safe to run again: the role, the certificate and the clocks' port that are there already are kept.

      1. Publishes ScheduleApp Server to a folder of its own first, so a build that fails changes nothing.
      2. Stops the service if it's there, and copies the build to Program Files\ScheduleApp\Server.
      3. Makes the role (Setup-Database.ps1), its password in the service's own file, and writes the server's settings
         beside it: %ProgramData%\ScheduleApp\Server\server.json. Only the service, SYSTEM and Administrators can read that
         folder and the backups'.
      4. Makes the server's certificate there (docs/adr/0003).
      5. Opens the server's port, and the clocks', to the shop's own network in Windows Firewall.
      6. Brings the database up to date, a backup first, and starts the service.

    It ends with the certificate's fingerprint, which each PC compares before it trusts the server.

.PARAMETER ClockPort
    The port the punch clocks send their punches to (docs/adr/0018); 0 for none. Left out, it stays as it is, and is none on
    a first install: bring the earlier ScheduleApp's data in first (docs/import.md), as the import wants an empty database.

.PARAMETER PostgresPassword
    The postgres superuser's password. psql asks for it when it isn't given.
#>
[CmdletBinding()]
param(
    [int]$Port = 5294,
    [ValidateRange(0, 65535)][int]$ClockPort,
    [string]$Database = 'scheduleapp',
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [int]$PostgresPort = 5432,
    [string]$PostgresPassword,
    [string]$RolePassword
)

$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this in an administrator PowerShell: it sets up a Windows service and firewall rules.'
}

$serviceName = 'ScheduleAppServer'
$account = "NT SERVICE\$serviceName"
$program = Join-Path $env:ProgramFiles 'ScheduleApp\Server'
$exe = Join-Path $program 'ScheduleApp.Server.exe'
$folder = Join-Path $env:ProgramData 'ScheduleApp\Server'
$backups = Join-Path $env:ProgramData 'ScheduleApp\Backups'
$settingsFile = Join-Path $folder 'server.json'

if (-not $PSBoundParameters.ContainsKey('ClockPort') -and (Test-Path -LiteralPath $settingsFile)) {
    $ClockPort = [int](Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json).PunchClocks.Port
}

# A port another program holds would stop the service as it starts: found before anything is changed.
foreach ($wanted in @($Port, $ClockPort) | Where-Object { $_ }) {
    $holder = Get-NetTCPConnection -State Listen -LocalPort $wanted -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($holder) {
        $process = Get-Process -Id $holder.OwningProcess
        if ($process.Name -ne 'ScheduleApp.Server') { throw "$($process.Name) is using port $wanted. Stop it first, or give another port. Nothing was changed." }
    }
}

$published = Join-Path ([IO.Path]::GetTempPath()) "ScheduleApp.Server.$([Guid]::NewGuid().ToString('N'))"
try {
    Write-Host 'Building ScheduleApp Server...'
    & dotnet publish (Join-Path $PSScriptRoot '..\src\ScheduleApp.Server') --configuration Release --output $published --nologo -v quiet
    if ($LASTEXITCODE) { throw "dotnet publish failed ($LASTEXITCODE). Nothing was changed." }

    $service = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
    if ($service) { Stop-Service -Name $serviceName }
    & robocopy $published $program /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying to $program failed (robocopy's $LASTEXITCODE)." }
}
finally { Remove-Item -LiteralPath $published -Recurse -Force -ErrorAction SilentlyContinue }

if (-not $service) {
    & sc.exe create $serviceName binPath= "`"$exe`"" start= auto obj= $account DisplayName= 'ScheduleApp Server' | Out-Null
    if ($LASTEXITCODE) { throw "Couldn't install the service ($LASTEXITCODE)." }
    & sc.exe description $serviceName 'The ScheduleApp app on every PC reaches its database through it, and the punch clocks send their punches to it.' | Out-Null
    & sc.exe failure $serviceName reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
}

# The folders before what goes in them: a role's password, the certificate's key, and backups that are each the whole database.
foreach ($kept in $folder, $backups) {
    New-Item -ItemType Directory -Force -Path $kept | Out-Null
    & icacls $kept /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' "${account}:(OI)(CI)M" | Out-Null
    if ($LASTEXITCODE) { throw "Couldn't set who may read $kept ($LASTEXITCODE)." }
}

$passFile = Join-Path $folder 'pgpass.conf'
$role = @{ Port = $PostgresPort; PgPassFile = $passFile; PostgresBin = $PostgresBin }
if ($PostgresPassword) { $role.PostgresPassword = $PostgresPassword }
if ($RolePassword) { $role.RolePassword = $RolePassword }
& (Join-Path $PSScriptRoot 'Setup-Database.ps1') @role

$settings = [ordered]@{
    ConnectionStrings = @{ Default = "Host=localhost;Port=$PostgresPort;Database=$Database;Username=scheduleapp;Passfile=$passFile" }
    Server = @{ DataFolder = $folder }
    Kestrel = @{ Endpoints = @{ Https = @{ Url = "https://*:$Port" } } }
    PunchClocks = @{ Port = $ClockPort }
}
[IO.File]::WriteAllText($settingsFile, ($settings | ConvertTo-Json -Depth 5))

$fingerprint = & $exe --fingerprint "--Server:DataFolder=$folder"
if ($LASTEXITCODE) { throw "ScheduleApp Server couldn't make its certificate ($LASTEXITCODE)." }

$rules = @{ $serviceName = @('ScheduleApp Server', $Port); "$($serviceName)Clocks" = @('ScheduleApp Server (punch clocks)', $ClockPort) }
foreach ($rule in $rules.GetEnumerator()) {
    Remove-NetFirewallRule -Name $rule.Key -ErrorAction SilentlyContinue
    if ($rule.Value[1]) {
        New-NetFirewallRule -Name $rule.Key -DisplayName $rule.Value[0] -Direction Inbound -Protocol TCP -LocalPort $rule.Value[1] `
            -RemoteAddress LocalSubnet -Profile Private -Action Allow | Out-Null
    }
}

# An update can take longer than Windows gives a service to start, and one that fails says why here.
& $exe --update-database "--Server:DataFolder=$folder"
if ($LASTEXITCODE) { throw "ScheduleApp Server couldn't bring $Database up to its version ($LASTEXITCODE), so it wasn't started." }
Start-Service -Name $serviceName

Write-Host ''
Write-Host "ScheduleApp Server is running on port $Port. $(if ($ClockPort) { "The punch clocks send to port $ClockPort." } else { 'It takes no uploads from punch clocks yet: run this again with -ClockPort for that.' })"
Write-Host "Its certificate's fingerprint, for each PC to compare before trusting it:"
Write-Host "    $fingerprint"
