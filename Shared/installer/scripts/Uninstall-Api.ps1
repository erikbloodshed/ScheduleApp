<#
.SYNOPSIS
    Removes the API from this PC: its service and firewall rule, and its data folder, with its key. Run it in an
    administrator PowerShell.

.DESCRIPTION
    Takes the API out of the installed the app, leaving the app as it is: by setup's own copy
    (--no-<api>, as its Remove the API does), or for an install from before setup, the MSI's API
    feature, found by its upgrade code. Then it deletes %ProgramData%\<App>\<Api>, with the
    key, the role's password and the logs, which setup's removal keeps, so a later setup makes a new key. It also takes away a per-user copy an earlier Install-<Api>.ps1 put in this Windows user's
    profile. The database is left as it is: the API only ever read it.
.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\Uninstall-<Api>.ps1 gives it.

#>
[CmdletBinding()]
param(
    [string]$AppFile
)

$ErrorActionPreference = 'Stop'

# What the app and its API are, for this script, which is every app's of the shop's that runs one as a Windows service
# (the repository's docs/adr/0003).
# Not a default in param(): Windows PowerShell hasn't worked $PSScriptRoot out there when it's run with -File.
if (-not $AppFile) { $AppFile = Join-Path $PSScriptRoot 'app.psd1' }
$about = Import-PowerShellDataFile -LiteralPath $AppFile
$appName, $api = $about.Name, $about.Api
if (-not $api) { throw "$appName runs no API." }
$title, $folder, $serviceName = $api.Title, $api.Folder, $api.Service
$dataFolder = Join-Path $env:ProgramData "$appName\$folder"

$setupEntryKey = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$appName"

$legacyFolder = Join-Path $env:LOCALAPPDATA "Programs\$appName.$folder"
$legacyExe = Join-Path $legacyFolder "$appName.$folder.exe"
$legacyStartup = Join-Path ([Environment]::GetFolderPath('Startup')) "$appName $title.lnk"

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "Removing the $title needs an administrator: open PowerShell as an administrator and run this again."
}

$setupEntry = Get-ItemProperty -LiteralPath $setupEntryKey -ErrorAction SilentlyContinue
if ((Get-Service -Name $serviceName -ErrorAction SilentlyContinue) -and $setupEntry -and $setupEntry.PSObject.Properties["${appName}Setup"]) {
    Write-Host "Removing the $title from $appName $($setupEntry.DisplayVersion)..."
    $cached = ($setupEntry.QuietUninstallString -split '"')[1]
    $remove = Start-Process -FilePath $cached -ArgumentList "--no-$($api.Switch)", '--yes' -Wait -PassThru
    if ($remove.ExitCode -ne 0) {
        throw "Removing the $title failed (setup's exit code $($remove.ExitCode)). What it did is in %ProgramData%\$appName\Setup\Logs."
    }
    Write-Host "Removed the $title service and its firewall rule."
}
elseif (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    foreach ($product in @($installer.RelatedProducts($about.MsiUpgradeCode))) {
        Write-Host "Removing the $title from $appName ($product)..."
        $remove = Start-Process msiexec.exe -ArgumentList '/i', $product, "REMOVE=$folder", '/passive', '/norestart' -Wait -PassThru
        if ($remove.ExitCode -notin 0, 3010) {
            throw "Removing the $title failed (msiexec exit code $($remove.ExitCode))."
        }
    }
    if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
        throw "The $serviceName service is still there, though neither setup nor the MSI installed $appName with it."
    }
    Write-Host "Removed the $title service and its firewall rule."
}
else {
    Write-Host "The $title service isn't installed."
}

if (Test-Path -LiteralPath $dataFolder) {
    Remove-Item -LiteralPath $dataFolder -Recurse -Force
    Write-Host "Removed $dataFolder, with the key."
}

# A per-user copy from before the API came with the MSI.
$running = Get-Process -Name "$appName.$folder" -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $legacyExe }
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
}
if (Test-Path -LiteralPath $legacyStartup) {
    Remove-Item -LiteralPath $legacyStartup -Force
    Write-Host "Removed $legacyStartup"
}
Get-NetFirewallRule -DisplayName "$appName $title" -ErrorAction SilentlyContinue |
    Where-Object { ($_ | Get-NetFirewallApplicationFilter).Program -eq $legacyExe } |
    Remove-NetFirewallRule
if (Test-Path -LiteralPath $legacyFolder) {
    Remove-Item -LiteralPath $legacyFolder -Recurse -Force
    Write-Host "Removed $legacyFolder"
}
