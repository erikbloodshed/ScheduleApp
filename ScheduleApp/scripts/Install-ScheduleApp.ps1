<#
.SYNOPSIS
    Installs ScheduleApp on this PC for the Windows user running it, or updates the copy already installed.

.DESCRIPTION
    Publishes the app (src\ScheduleApp.Maui, Release: framework-dependent ReadyToRun, unpackaged, with the Windows App
    SDK in its folder) to a temporary folder, then copies it to a folder of the user's own and puts a "ScheduleApp"
    shortcut in the Start menu and on the Desktop. A publish that fails leaves the installed copy as it was.

    An installed copy that's open is closed first, as its own Close does. One that's asking about changes not saved stays
    open, and the script stops there: answer it, close the app, and run this again. Nothing is ever lost by updating.

    Whatever an earlier version left in the folder goes, apart from a logs folder. The app keeps its view state, its log and its
    web view's folder in %LocalAppData%\ScheduleApp\Maui, which this never touches. The app holds no data: ScheduleApp Server does,
    and brings its database up to its version as it starts.

    Building needs what building from source does: the .NET SDK in global.json, the maui-windows workload, and the
    SYNCFUSION_LICENSE_KEY user environment variable, which the build compiles into the app.

.PARAMETER InstallFolder
    Where the app goes. Defaults to %LocalAppData%\Programs\ScheduleApp.

.PARAMETER NoDesktopShortcut
    Don't put a shortcut on the Desktop.

.PARAMETER ServerAddress
    ScheduleApp Server's address, such as https://office-pc:5294, written to installation.ini beside the app. Without it, the
    app talks to the one it was built with (https://localhost:5294), or the one an earlier run wrote.

.PARAMETER Fingerprint
    The server certificate's SHA-256 fingerprint, as Setup-Server.ps1 printed it. Without it, the app shows the
    fingerprint the first time it connects, to be compared before it's trusted.

.PARAMETER NoStartMenuShortcut
    Don't put a shortcut in the Start menu. With -NoDesktopShortcut too, a trial install into a folder of its own leaves
    nothing behind outside that folder.
#>
[CmdletBinding()]
param(
    [string]$InstallFolder = (Join-Path $env:LOCALAPPDATA 'Programs\ScheduleApp'),
    [switch]$NoDesktopShortcut,
    [switch]$NoStartMenuShortcut,
    [string]$ServerAddress,
    [ValidatePattern('^([0-9A-Fa-f]{2}:?){32}$')]
    [string]$Fingerprint
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src\ScheduleApp.Maui\ScheduleApp.Maui.csproj'
$exe = Join-Path $InstallFolder 'ScheduleApp.Maui.exe'

# A copy running from the install folder holds its files: closed as its Close button does, so a copy asking about
# changes not saved stays open rather than losing them.
function Close-InstalledCopy([string]$Name) {
    $path = Join-Path $InstallFolder "$Name.exe"
    $running = @(Get-Process -Name $Name -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $path })
    if (-not $running) {
        return
    }

    Write-Host "Closing the installed $Name..."
    $running | ForEach-Object { [void]$_.CloseMainWindow() }
    $running | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
    if (@($running | Where-Object { -not $_.HasExited })) {
        throw "The installed $Name is still open, most likely asking whether to save changes. Answer it, close the app, and run this again."
    }
}

# The license key is compiled into the app, and the build fails without it. A shell opened before the variable was
# set doesn't have it, so it's read from the user's environment too. Never printed.
if (-not $env:SYNCFUSION_LICENSE_KEY) {
    $env:SYNCFUSION_LICENSE_KEY = [Environment]::GetEnvironmentVariable('SYNCFUSION_LICENSE_KEY', 'User')
}
if (-not $env:SYNCFUSION_LICENSE_KEY) {
    throw 'The SYNCFUSION_LICENSE_KEY user environment variable is not set, and the build compiles it into the app. Set it, open a new PowerShell, and run this again.'
}

if (-not ((dotnet workload list 2>$null) -match '^\s*maui-windows\b')) {
    throw 'The maui-windows workload is not installed. In an administrator terminal: dotnet workload install maui-windows --skip-manifest-update'
}


# Published to a folder of its own first, so a build that fails leaves the installed copy alone.
$published = Join-Path ([IO.Path]::GetTempPath()) "ScheduleApp.$([Guid]::NewGuid().ToString('N'))"
Write-Host 'Publishing (a few minutes)...'
dotnet publish $project --configuration Release --output $published --nologo
if ($LASTEXITCODE -ne 0) {
    $failedWith = $LASTEXITCODE
    Remove-Item -LiteralPath $published -Recurse -Force -ErrorAction SilentlyContinue
    throw "dotnet publish failed with exit code $failedWith."
}

try {
    Close-InstalledCopy 'ScheduleApp.Maui'
}
catch {
    Remove-Item -LiteralPath $published -Recurse -Force -ErrorAction SilentlyContinue
    throw
}

# The folder is made to hold what was published and no more: copying over it would leave what an earlier version
# needed and this one doesn't.
Write-Host "Copying to $InstallFolder ..."
& robocopy $published $InstallFolder /MIR /XD logs /NFL /NDL /NJH /NJS /NP | Out-Null
$copied = $LASTEXITCODE
Remove-Item -LiteralPath $published -Recurse -Force -ErrorAction SilentlyContinue
if ($copied -ge 8) {
    throw "Copying to $InstallFolder failed (robocopy's exit code $copied). If something has a file there open, close it and run this again."
}

# Which ScheduleApp Server the app talks to, in installation.ini: without -ServerAddress, the one the app was
# built with (this PC's, https://localhost:5294), or an installation.ini an earlier run left.
if ($ServerAddress) {
    $ini = "[Server]`r`nAddress=$ServerAddress`r`n"
    if ($Fingerprint) {
        $ini += "Fingerprint=$Fingerprint`r`n"
    }
    [IO.File]::WriteAllText((Join-Path $InstallFolder 'installation.ini'), $ini)
}

function New-Shortcut([string]$Path) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $InstallFolder
    $shortcut.Description = 'Schedules, attendance and payroll.'
    $shortcut.IconLocation = "$exe,0"
    $shortcut.Save()
}

if (-not $NoStartMenuShortcut) {
    $startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'ScheduleApp.lnk'
    New-Shortcut $startMenu
    Write-Host "Start menu shortcut: $startMenu"
}

if (-not $NoDesktopShortcut) {
    $desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ScheduleApp.lnk'
    New-Shortcut $desktop
    Write-Host "Desktop shortcut: $desktop"
}

Write-Host ''
Write-Host "Installed in $InstallFolder. Open ScheduleApp from the Start menu or the Desktop, or run `"$exe`"."
