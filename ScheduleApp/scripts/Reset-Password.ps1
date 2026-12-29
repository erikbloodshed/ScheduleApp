<#
.SYNOPSIS
    Gives a ScheduleApp user a new password, for one forgotten, and ends their sign-ins.

.DESCRIPTION
    Run it on the PC that holds ScheduleApp's database, in an administrator PowerShell when ScheduleApp Server is installed as a service
    (its settings are readable only by Administrators). It asks for the new password twice, and ScheduleApp Server itself hashes
    and saves it (ScheduleApp.Server.exe --reset-password), as a password set in the app is. A user made inactive is made
    active again. For the last administrator's forgotten password, this is the way back in.

.PARAMETER UserName
    The user whose password is reset.

.PARAMETER ServerExe
    ScheduleApp Server's executable. Defaults to the installed one.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Reset-Password.ps1 -UserName ana
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$UserName,
    [string]$ServerExe = (Join-Path $env:ProgramFiles 'ScheduleApp\Server\ScheduleApp.Server.exe')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $ServerExe)) {
    throw "ScheduleApp Server isn't at $ServerExe. Name it with -ServerExe."
}

function Read-Password([string]$Prompt) {
    $secure = Read-Host -Prompt $Prompt -AsSecureString
    return [Runtime.InteropServices.Marshal]::PtrToStringUni([Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($secure))
}

$password = Read-Password "New password for $UserName"
if ($password -cne (Read-Password 'Type it again')) {
    throw "The two passwords aren't the same. Nothing was changed."
}

$password | & $ServerExe --reset-password $UserName
if ($LASTEXITCODE) { throw "ScheduleApp Server couldn't reset the password ($LASTEXITCODE)." }
