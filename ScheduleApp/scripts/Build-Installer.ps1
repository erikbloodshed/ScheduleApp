<#
.SYNOPSIS
    Builds ScheduleApp's setup, ScheduleApp-Setup-<version>.exe (or, with -Offline, -Offline.exe), into artifacts\installer:
    one file that installs the app, ScheduleApp Server and whatever a PC lacks, and puts everything back if anything fails
    (docs/adr/0026).

.DESCRIPTION
    Publishes the app and the server (Release, framework-dependent) and setup itself (NativeAOT), each saying the setup's
    version; gathers the administrator's scripts and the prerequisites' list (Shared\installer\prerequisites.json); then
    has setup append them all to itself (its pack command). With -Offline, the prerequisites are downloaded once into
    artifacts\installer\prerequisites, each checked against the list (WebView2's by Microsoft's signature), and carried too.

    Building needs what building from source does: the .NET SDK in global.json, the maui-windows workload, and the
    SYNCFUSION_LICENSE_KEY user environment variable, which the build compiles into the app, so the setup carries the
    key: keep it within the shop. NativeAOT also needs Visual Studio's C++ tools (its linker).

    The setup is unsigned, so Windows' SmartScreen may warn before its first run on a PC (More info, then Run anyway).

.PARAMETER Version
    The setup's version, three numbers. Defaults to the app's ApplicationDisplayVersion (1.0) and the count of commits that
    changed ScheduleApp or what it's built from, so each such commit's setup is newer than the last one's.

.PARAMETER Offline
    Carries every prerequisite inside, for a PC with no internet: several hundred MB.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')][string]$Version,
    [switch]$Offline
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$repo = Split-Path -Parent $PSScriptRoot
$top = Split-Path -Parent $repo
$artifacts = Join-Path $repo 'artifacts\installer'
$appProject = Join-Path $repo 'src\ScheduleApp.Maui\ScheduleApp.Maui.csproj'
$prerequisitesFile = Join-Path $top 'Shared\installer\prerequisites.json'
$built = @{}
foreach ($part in 'app', 'service', 'setup', 'scripts', 'packed-prerequisites') { $built[$part] = Join-Path $artifacts $part }

# What the setup is built from, from the repository's top. --full-history counts merges too, so a version never drops.
$paths = '.', ':(top)Shared', ':(top)Directory.Build.props', ':(top)Directory.Packages.props', ':(top)global.json'
if (-not $Version) {
    $display = ([xml](Get-Content -LiteralPath $appProject -Raw)).Project.PropertyGroup.ApplicationDisplayVersion | Where-Object { $_ } | Select-Object -First 1
    $commits = git -C $repo rev-list --count --full-history HEAD -- @paths
    if ($LASTEXITCODE -or -not $display) { throw 'Could not work out the version: pass -Version.' }
    $Version = "$display.$commits"
}
if (git -C $repo status --porcelain -- @paths) {
    Write-Warning 'The working tree has changes not committed: the setup carries them, under the last commit''s version.'
}

# A shell opened before the variable was set doesn't have it, so it's read from the user's environment too. Never printed.
if (-not $env:SYNCFUSION_LICENSE_KEY) { $env:SYNCFUSION_LICENSE_KEY = [Environment]::GetEnvironmentVariable('SYNCFUSION_LICENSE_KEY', 'User') }
if (-not $env:SYNCFUSION_LICENSE_KEY) {
    throw 'The SYNCFUSION_LICENSE_KEY user environment variable is not set, and the build compiles it into the app. Set it, open a new PowerShell, and run this again.'
}
if (-not ((dotnet workload list 2>$null) -match '^\s*maui-windows\b')) {
    throw 'The maui-windows workload is not installed. In an administrator terminal: dotnet workload install maui-windows --skip-manifest-update'
}

# Fresh folders, so the setup carries what these publishes made and nothing an earlier one left.
foreach ($folder in $built.Values) {
    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
}

function Publish-Part([string]$What, [string]$Project, [string]$To, [string]$VersionProperty) {
    Write-Host "Publishing $What $Version..."
    dotnet publish $Project --configuration Release --output $To --nologo -v quiet "-p:$VersionProperty=$Version" | Out-Host
    if ($LASTEXITCODE) { throw "dotnet publish of $What failed ($LASTEXITCODE)." }
}
Publish-Part 'the app' $appProject $built['app'] 'ApplicationDisplayVersion'
Publish-Part 'ScheduleApp Server' (Join-Path $repo 'src\ScheduleApp.Server\ScheduleApp.Server.csproj') $built['service'] 'Version'
Publish-Part 'setup' (Join-Path $repo 'installer\ScheduleApp.Setup\ScheduleApp.Setup.csproj') $built['setup'] 'Version'

# ScheduleApp Server refuses an app of another version than its own (docs/adr/0002), so a build that lost it would install
# an app that can't be signed in to.
foreach ($program in (Join-Path $built['app'] 'ScheduleApp.Maui.exe'), (Join-Path $built['service'] 'ScheduleApp.Server.exe')) {
    $says = ((Get-Item -LiteralPath $program).VersionInfo.ProductVersion -split '\+')[0]
    if ($says -ne $Version) { throw "$program says it's version $says, not $Version." }
}

# Setup runs the first; the second is the way back in for a forgotten password, in Program Files\ScheduleApp\Scripts.
foreach ($script in 'Setup-Database.ps1', 'Reset-Password.ps1') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination $built['scripts'] }
Copy-Item -LiteralPath $prerequisitesFile -Destination $built['packed-prerequisites']

if ($Offline) {
    function Test-Prerequisite($Item, [string]$File) {
        if (-not (Test-Path -LiteralPath $File)) { return $false }
        if ($Item.sha512) { return (Get-FileHash -LiteralPath $File -Algorithm SHA512).Hash -eq $Item.sha512 }
        if ($Item.sha256) { return (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -eq $Item.sha256 }
        $signature = Get-AuthenticodeSignature -LiteralPath $File
        $signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject -match "(^|, )O=$([regex]::Escape($Item.signer))(,|$)"
    }
    $downloads = Join-Path $artifacts 'prerequisites'
    New-Item -ItemType Directory -Force -Path $downloads | Out-Null
    # WebView2's own entry downloads the rest as it runs: the whole installer is another entry.
    foreach ($item in (Get-Content -LiteralPath $prerequisitesFile -Raw | ConvertFrom-Json).prerequisites | Where-Object id -NE 'WebView2') {
        $file = Join-Path $downloads $item.file
        if (-not (Test-Prerequisite $item $file)) {
            Write-Host "Downloading $($item.name) $($item.version)..."
            Invoke-WebRequest -Uri $item.url -OutFile $file
            if (-not (Test-Prerequisite $item $file)) {
                Remove-Item -LiteralPath $file -Force
                throw "$($item.file), from $($item.url), isn't the file prerequisites.json names (its hash or signature). Nothing was built from it."
            }
        }
        Copy-Item -LiteralPath $file -Destination $built['packed-prerequisites']
    }
}

# Setup asks for an administrator to run; packing needs none, so it's run as the invoker, for this command alone.
$setup = Join-Path $artifacts "ScheduleApp-Setup-$Version$(if ($Offline) { '-Offline' }).exe"
Write-Host "Packing $(Split-Path -Leaf $setup)..."
$previous = $env:__COMPAT_LAYER
$env:__COMPAT_LAYER = 'RunAsInvoker'
try {
    & (Join-Path $built['setup'] 'ScheduleApp-Setup.exe') --pack --version $Version --app $built['app'] --service-files $built['service'] `
        --scripts $built['scripts'] --prerequisites $built['packed-prerequisites'] --out $setup
    if ($LASTEXITCODE) { throw "Packing the setup failed ($LASTEXITCODE)." }
}
finally { $env:__COMPAT_LAYER = $previous }
Write-Host "Built $setup ($([Math]::Round((Get-Item -LiteralPath $setup).Length / 1MB)) MB)."
