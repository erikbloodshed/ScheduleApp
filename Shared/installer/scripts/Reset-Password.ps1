<#
.SYNOPSIS
    Clears the app's password, for when it's been forgotten: the app then asks for a new one as it opens.

.DESCRIPTION
    Run it on the PC that holds the the app database, as a Windows user whose %APPDATA%\postgresql\pgpass.conf has
    the app's role's password (the user the app runs as). It asks before it clears anything. The password's hash and salt
    are set to nothing in the access_settings table; the auto-lock's minutes stay as they were. The next time the app
    opens, or its window is locked, it asks for a new password, twice, and that sets it.

    It's the way back in, so it's as safe as that Windows account: whoever can sign in to Windows as that user can run it.

.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\Reset-Password.ps1 gives it.

.PARAMETER Database
    The database to clear it in. Defaults to the app's: the one setup (or the MSI before it) installed on this PC
    (HKLM\Software\<App>, DatabaseName), or else the one it had to itself (its appsettings.json).

.PARAMETER User
    The PostgreSQL role to connect as. Defaults to the app's.

.PARAMETER Psql
    PostgreSQL's psql. Defaults to PostgreSQL 19's.

.PARAMETER Force
    Clears it without asking first.
#>
[CmdletBinding()]
param(
    [string]$AppFile,
    [string]$Database,
    [string]$User,
    [string]$Server,
    [int]$Port = 5432,
    [string]$Psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe',
    [switch]$Force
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
if (-not $User) { $User = $appRole }
if (-not $Server) {
    # The PC the database is on: another than this one where setup was told so (the repository's docs/adr/0005).
    $holder = (Get-ItemProperty -LiteralPath "HKLM:\Software\$appName" -Name DatabaseServer -ErrorAction SilentlyContinue).DatabaseServer
    # The installer from before setup wrote this PC here too, by name or as localhost.
    if ($holder -in 'localhost', '127.0.0.1', '::1', '.', $env:COMPUTERNAME) { $holder = $null }
    $Server = if ($holder) { $holder } else { 'localhost' }
}

if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw "A database name here is letters, digits and underscores, and $Database isn't."
}
if (-not (Test-Path -LiteralPath $Psql)) {
    throw "psql wasn't found at $Psql. Pass -Psql with where it is."
}

if (-not $Force) {
    $answer = Read-Host "Clear the $appName password in the $Database database? The app will ask for a new one. (y/N)"
    if ($answer -notmatch '^(y|yes)$') {
        Write-Host 'Nothing was changed.'
        return
    }
}

$sql = 'UPDATE access_settings SET password_hash = NULL, password_salt = NULL, password_changed_at = NULL WHERE password_hash IS NOT NULL'
# In the app's section of the database, or where its tables were before it had one.
$connection = "dbname=$Database options=-csearch_path=$section,public"
if ($Server -ne 'localhost') {
    # Another PC's, as the app reaches it: encrypted, and by PostgreSQL itself.
    $env:PGSSLMODE = 'require'
    $env:PGCHANNELBINDING = 'require'
}
$ErrorActionPreference = 'Continue'
$output = & $Psql --host $Server --port $Port --username $User --dbname $connection --no-password --no-psqlrc `
    --set ON_ERROR_STOP=1 --command $sql 2>&1 | Out-String
$exitCode = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
if ($exitCode -ne 0) {
    Write-Host $output.Trim()
    throw "psql couldn't clear the password (exit code $exitCode). $User's password has to be in pgpass.conf, and the database up to date (dotnet ef database update)."
}

if ($output.Trim() -eq 'UPDATE 0') {
    Write-Host 'There was no password to clear: the app already asks for a new one.'
}
else {
    Write-Host 'The password was cleared: the app asks for a new one as it opens, or when its window is next locked.'
}
