<#
.SYNOPSIS
    Tries setup for real on this PC (docs/adr/0026), on a test copy of ScheduleApp Server beside the shop's: a first install, an
    update, a repair and an uninstall, each failing and cut short by a power cut at points across it, then done, checking
    each time what the test copy has.

.DESCRIPTION
    Run it in an administrator PowerShell, after scripts\Build-Installer.ps1: it uses the newest
    artifacts\installer\ScheduleApp-Setup-*.exe, or -Setup. The test copy is setup's --test-instance: Program
    Files\ScheduleApp-<Name>, the service ScheduleAppServer<Name> on port 5299, a database
    and a role of its own, both scheduleapp_setup<name>, its own registry key, Apps & features entry, firewall rules and
    recovery task.

    After each run it reads what the test copy has (its service, folders, registry key, entry and the version it shows,
    firewall rules, database, role, recovery task) and compares it with what it should
    be: what was there before, after a failure or a power cut put back; the install, after one that's done. Each kind of
    run is failed only at points it reaches: a run armed where it never goes is put back and ends 87, which is checked
    too. A failed update, repair or uninstall must leave the test copy answering as before.

    The update is the same setup over the test copy, its Apps & features entry made to say 1.0.0: setup takes it for an
    older install and updates it, its database copied aside and brought up, its files set aside, as for a new version. The
    punch clocks are then let in on a port of the test copy's own, and shut out again.

    Setup keeps the postgres password for this PC, as it does on any server's PC (%ProgramData%\Tinapayan\Postgres):
    where it isn't kept yet, it's taken from this Windows user's own pgpass.conf and given to setup (setup keeps it out
    of its log). What an earlier run left of the test copy (not a service or an entry: uninstall those first) is taken
    away first. At the end the test copy is uninstalled, and its database, role, registry key and data folder, which an
    uninstall leaves, taken away, and checked gone; setup's logs stay, in %ProgramData%\ScheduleApp-<Name>\Setup\Logs.
    The shop's ScheduleApp Server (its service, /status and how many updates its database has) is read before and after: it must be as
    it was. A run that names any database but the test copy's stops everything there.

.PARAMETER Setup
    The setup to try. Defaults to the newest artifacts\installer\ScheduleApp-Setup-*.exe.

.PARAMETER Name
    The test copy's name. Defaults to Test.
#>
[CmdletBinding()]
param(
    [string]$Setup,
    [ValidatePattern('^[A-Za-z0-9]{1,20}$')]
    [string]$Name = 'Test'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Setup changes services, the firewall and HKLM: open PowerShell as an administrator and run this again.'
}
if (-not $Setup) {
    $Setup = (Get-ChildItem (Join-Path $repo 'artifacts\installer\ScheduleApp-Setup-*.exe') | Where-Object Name -NotLike '*-Offline.exe' |
        Sort-Object LastWriteTime | Select-Object -Last 1).FullName
}
if (-not $Setup -or -not (Test-Path -LiteralPath $Setup)) { throw 'No setup to try: run scripts\Build-Installer.ps1 first, or give -Setup.' }
$version = (Split-Path -Leaf $Setup) -replace '^ScheduleApp-Setup-(.+)\.exe$', '$1'

$service = "ScheduleAppServer$Name"
$folder = Join-Path $env:ProgramFiles "ScheduleApp-$Name"
$data = Join-Path $env:ProgramData "ScheduleApp-$Name"
$key = "HKLM:\Software\ScheduleApp-$Name"
$entry = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ScheduleApp-$Name"
$task = "ScheduleApp-$Name setup recovery"
$database = "scheduleapp_setup$($Name.ToLowerInvariant())"
$role = $database
$shopDatabase = 'scheduleapp'
$serverSettings = Join-Path $data 'Server\server.json'
$port = 5299
$clockPort = 18099
$psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'
$ownPass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'
$keptPass = 'Tinapayan', 'TinapayanMMS', 'TinapayanRMS' | ForEach-Object { Join-Path $env:ProgramData "$_\Postgres\pgpass.conf" } |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $keptPass) { $keptPass = Join-Path $env:ProgramData 'Tinapayan\Postgres\pgpass.conf' }

# One value from PostgreSQL, as postgres: with the password setup keeps, or this user's own before setup keeps it.
function Get-Postgres([string]$Sql, [string]$In = 'postgres') {
    $env:PGPASSFILE = if (Test-Path -LiteralPath $keptPass) { $keptPass } else { $ownPass }
    & $psql -h localhost -U postgres -d $In --no-password -q -At -c $Sql
}

function Get-Answer {
    try { (Invoke-RestMethod "https://localhost:$port/status" -SkipCertificateCheck -TimeoutSec 5).version } catch { 'no answer' }
}

# The test copy's answer, waited for a while when one is expected: a service starts before it answers.
function Wait-Answer([string]$Expected) {
    $giveUpAt = (Get-Date).AddSeconds(60)
    do {
        $answer = Get-Answer
        if ($answer -eq $Expected) { return $answer }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $giveUpAt)
    $answer
}

# The shop's ScheduleApp Server, which no run may touch.
function Get-Shop {
    $answer = try { (Invoke-RestMethod 'https://localhost:5294/status' -SkipCertificateCheck -TimeoutSec 5).version } catch { 'no answer' }
    $has = Get-Postgres "SELECT count(*) FROM pg_database WHERE datname = '$shopDatabase'"
    $updates = if ($has -eq '1') { Get-Postgres 'SELECT count(*) FROM schedule."__EFMigrationsHistory"' $shopDatabase } else { 'no' }
    "service $((Get-Service ScheduleAppServer -ErrorAction SilentlyContinue).Status), answers $answer, its database with $updates updates"
}

# Stops everything the moment setup names a database that isn't the test copy's.
function Assert-OwnDatabase {
    $named = [regex]::Matches((Get-LastLog), '\bto apply to (\w+)|(\w+) is up to date\b|\bMade (\w+), with\b') | ForEach-Object { $_.Groups[1].Value + $_.Groups[2].Value + $_.Groups[3].Value }
    $others = @($named | Where-Object { $_ -ne $database } | Select-Object -Unique)
    if ($others) {
        throw "STOPPED: setup opened $($others -join ', '), not the test copy's database. If it's the shop's, its Before-update backup is in %ProgramData%\ScheduleApp\Backups. The test copy is left as it is: uninstall it (Settings > Apps)."
    }
}

# The punch clocks' port in the test copy's settings, 0 for none.
function Get-ClockPort {
    if (Test-Path -LiteralPath $serverSettings) { [int](Get-Content -LiteralPath $serverSettings -Raw | ConvertFrom-Json).PunchClocks.Port } else { 0 }
}

# What the test copy has on this PC, in one line.
function Get-TestCopy {
    $rules = @(Get-NetFirewallRule -DisplayName "ScheduleApp ($Name) Server*" -ErrorAction SilentlyContinue).Count
    $hasDatabase = (Get-Postgres "SELECT count(*) FROM pg_database WHERE datname = '$database'") -eq '1'
    $hasRole = (Get-Postgres "SELECT count(*) FROM pg_roles WHERE rolname = '$role'") -eq '1'
    $hasTask = [bool](schtasks /Query /TN $task 2>$null)
    $shown = (Get-ItemProperty -LiteralPath $entry -ErrorAction SilentlyContinue).DisplayVersion
    "service:$([bool](Get-Service $service -ErrorAction SilentlyContinue)) folder:$(Test-Path $folder) staged:$(Test-Path "$folder.new") aside:$(Test-Path "$folder.rollback") " +
    "key:$(Test-Path $key) entry:$(Test-Path $entry) shown:$shown rules:$rules database:$hasDatabase clocks:$(Get-ClockPort) role:$hasRole task:$hasTask"
}

$nothing = 'service:False folder:False staged:False aside:False key:False entry:False shown: rules:0 database:False clocks:0 role:False task:False'
function Get-Installed([string]$Shown, [int]$Clocks = 0) {
    "service:True folder:True staged:False aside:False key:True entry:True shown:$Shown rules:$(if ($Clocks) { 3 } else { 2 }) database:True clocks:$Clocks role:True task:False"
}

# What an uninstall leaves of the test copy (its database, its role, its registry key with ServerConfigured, its data
# folder but setup's logs) taken away, and what couldn't be, said.
function Remove-Leftovers {
    $problems = @()
    $null = Get-Postgres "DROP DATABASE IF EXISTS `"$database`" WITH (FORCE)"
    $null = Get-Postgres "DROP ROLE IF EXISTS `"$role`""
    # Through the hive's own handle, as setup and reg.exe delete: Remove-Item opens HKLM\Software for writing too, which
    # Windows can refuse even an administrator.
    if (Test-Path -LiteralPath $key) {
        try {
            $hive = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', 'Registry64')
            try { $hive.DeleteSubKeyTree("Software\ScheduleApp-$Name", $false) } finally { $hive.Dispose() }
        }
        catch { $problems += "the key $key`: $($_.Exception.Message)" }
    }
    foreach ($left in Get-ChildItem -LiteralPath $data -Force -ErrorAction SilentlyContinue | Where-Object Name -NE 'Setup') {
        try { Remove-Item -LiteralPath $left.FullName -Recurse -Force } catch { $problems += "$($left.FullName): $($_.Exception.Message)" }
    }
    foreach ($left in Get-ChildItem -LiteralPath (Join-Path $data 'Setup') -Force -ErrorAction SilentlyContinue | Where-Object Name -NE 'Logs') {
        try { Remove-Item -LiteralPath $left.FullName -Recurse -Force } catch { $problems += "$($left.FullName): $($_.Exception.Message)" }
    }
    $problems
}

# What the last run's log says: setup writes one per run, in its own folder, the uninstall's temp copy too.
function Get-LastLog {
    $log = Get-ChildItem -LiteralPath (Join-Path $data 'Setup\Logs') -Filter 'setup-*.log' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
    if ($log) { Get-Content -LiteralPath $log.FullName -Raw } else { '' }
}

$results = [Collections.Generic.List[string]]::new()
function Test-That([string]$What, [bool]$Ok, [string]$Seen = '') {
    $line = "$(if ($Ok) { 'PASS' } else { 'FAIL' })  $What$(if (-not $Ok -and $Seen) { "  (saw: $Seen)" })"
    $results.Add($line)
    Write-Host $line -ForegroundColor $(if ($Ok) { 'Green' } else { 'Red' })
}

function Invoke-Setup([string[]]$Arguments) {
    & $Setup @Arguments --yes --test-instance $Name | Out-Host
    $code = $LASTEXITCODE
    Assert-OwnDatabase
    $code
}

# Setup's own copy, as Apps & features runs it for an uninstall.
function Invoke-Uninstall([string[]]$Arguments) {
    $cached = ((Get-ItemProperty -LiteralPath $entry).QuietUninstallString -split '"')[1]
    & $cached --uninstall --yes --test-instance $Name @Arguments | Out-Host
    $LASTEXITCODE
}

# A run failing at each point: failing there, by its log (not at something else on the way), ending 1603, and leaving
# the test copy as it was, answering as it did if it did.
function Test-Failing([string]$What, [scriptblock]$Run, [string[]]$Points, [string]$Before, [string]$Answers) {
    foreach ($point in $Points) {
        $code = & $Run @('--fail-after', $point)
        $failedThere = (Get-LastLog).Contains("made to fail at `"$point`", as a test")
        $left = Get-TestCopy
        Test-That "$What failing at '$point' fails there, ends 1603 and leaves the test copy as it was" ($failedThere -and $code -eq 1603 -and $left -eq $Before) "failed there: $failedThere, $code $left"
        if ($Answers) {
            $answer = Wait-Answer $Answers
            Test-That "... answering as $Answers" ($answer -eq $Answers) $answer
        }
    }
}

# A power cut at each point: setup stopped dead, a recovery task left, which (as Windows would start it) puts it back.
function Test-PowerCut([string]$What, [scriptblock]$Run, [string[]]$Points, [string]$Before, [string]$Answers) {
    foreach ($point in $Points) {
        $null = & $Run @('--fail-after', $point, '--crash')
        $cutThere = (Get-LastLog).Contains("made to stop dead at `"$point`", as a test")
        $cut = Get-TestCopy
        Test-That "a power cut in $What at '$point' stops it there and leaves a recovery task" ($cutThere -and $cut -match 'task:True') "stopped there: $cutThere, $cut"
        $code = Invoke-Setup @('--recover')
        $left = Get-TestCopy
        Test-That "... whose recovery puts the test copy back as it was" ($code -eq 0 -and $left -eq $Before) "$code $left"
        if ($Answers) {
            $answer = Wait-Answer $Answers
            Test-That "... answering as $Answers" ($answer -eq $Answers) $answer
        }
    }
}

# The postgres password, given where setup doesn't keep it yet; kept out of this script's output.
$given = @()
if (-not (Test-Path -LiteralPath $keptPass)) {
    $line = Get-Content -LiteralPath $ownPass -ErrorAction SilentlyContinue | Where-Object { $_ -match '^(localhost|\*):(5432|\*):\*:postgres:(.+)$' } | Select-Object -First 1
    if (-not $line) { throw "Neither setup's kept postgres password nor a postgres line in ${ownPass}: give setup the password once by hand." }
    $null = $line -match '^(localhost|\*):(5432|\*):\*:postgres:(.+)$'
    $given = @('--postgres-password', ($Matches[3] -replace '\\(.)', '$1'))
}

# What an earlier run left, taken away: never a test copy that's installed, or whose setup didn't finish.
if ((Get-Service $service -ErrorAction SilentlyContinue) -or (Test-Path -LiteralPath $entry) -or (Test-Path -LiteralPath (Join-Path $data 'Setup\journal.jsonl'))) {
    throw "The test copy ScheduleApp-$Name is installed, or its setup didn't finish: run `"$Setup`" --recover --test-instance $Name, then uninstall it (Settings > Apps), and run this again."
}
foreach ($problem in Remove-Leftovers) { Write-Warning "An earlier run's leftover couldn't be taken away: $problem" }

$shop = Get-Shop
$start = Get-TestCopy
Write-Host "Trying $Setup as the test copy ScheduleApp-$Name. The shop's ScheduleApp Server: $shop."
Test-That 'the test copy isn''t there to begin with' ($start -eq $nothing) $start

# 1. A first install: failing, and cut short, at points across it, each put back.
$install = { param([string[]]$Extra) Invoke-Setup (@('--server') + $given + $Extra) }
Test-Failing 'a first install' $install @('server role', 'swap in', 'registry ServerFingerprint', 'service started', 'server answered') $nothing ''
$code = & $install @('--fail-after', 'remove aside')
$saidSo = (Get-LastLog).Contains('which this run never reaches')
$left = Get-TestCopy
Test-That "a first install armed to fail where it never goes ('remove aside': it removes nothing) says so, ends 87 and leaves nothing" ($saidSo -and $code -eq 87 -and $left -eq $nothing) "said so: $saidSo, $code $left"
Test-PowerCut 'a first install' $install @('server role', 'swap in', 'service started') $nothing ''

# 2. The install.
$code = & $install @()
$installed = Get-Installed $version
$left = Get-TestCopy
Test-That 'the install ends 0, with everything there and no recovery task' ($code -eq 0 -and $left -eq $installed) "$code $left"
$answer = Wait-Answer $version
Test-That "... and the test copy answers as $version" ($answer -eq $version) $answer

# Without the install, there's nothing to update, repair or uninstall: what a run left is taken away below.
if (-not (Test-Path -LiteralPath $entry)) {
    Write-Host "The install failed, so the update, the repair and the uninstall weren't tried. Why is in setup's last log, in $data\Setup\Logs." -ForegroundColor Red
    $results.Add('FAIL  the update, the repair and the uninstall, not tried')
}
else {
    # 3. An update, setup taking the test copy for 1.0.0: failing, and cut short, each put back, the old version answering.
    Set-ItemProperty -LiteralPath $entry -Name DisplayVersion -Value '1.0.0'
    $older = Get-Installed '1.0.0'
    $update = { param([string[]]$Extra) Invoke-Setup $Extra }
    Test-Failing 'an update' $update @('database copied', 'swap aside', 'swap in', 'registry ServerFingerprint', 'service started', 'server answered') $older $version
    Test-PowerCut 'an update' $update @('database copied', 'swap aside', 'service started') $older $version
    $code = & $update @()
    $left = Get-TestCopy
    Test-That "the update ends 0, its entry saying $version, its data as it was" ($code -eq 0 -and $left -eq $installed) "$code $left"
    $answer = Wait-Answer $version
    Test-That '... answering' ($answer -eq $version) $answer

    # 4. The punch clocks let in: failing, put back; done, the clocks' own path answering there; and shut out again.
    $clocks = { param([string[]]$Extra) Invoke-Setup (@('--clock-port', "$clockPort") + $Extra) }
    Test-Failing 'letting the clocks in' $clocks @('write server.json', 'service started') $installed $version
    $code = & $clocks @()
    $left = Get-TestCopy
    Test-That 'letting the clocks in ends 0, with their port and its firewall rule there' ($code -eq 0 -and $left -eq (Get-Installed $version $clockPort)) "$code $left"
    $greeting = try { "$(Invoke-RestMethod "http://localhost:$clockPort/iclock/cdata?SN=SETUPTEST&options=all" -TimeoutSec 5)" } catch { "$_" }
    Test-That '... and a clock is greeted there' ($greeting -like 'GET OPTION FROM: SETUPTEST*') $greeting
    $code = Invoke-Setup @('--clock-port', '0')
    $left = Get-TestCopy
    Test-That 'shutting them out ends 0 and leaves the install as it was' ($code -eq 0 -and $left -eq $installed) "$code $left"

    # 5. A repair: failing, put back; done.
    $repair = { param([string[]]$Extra) Invoke-Setup (@('--repair') + $Extra) }
    Test-Failing 'a repair' $repair @('swap aside', 'service started') $installed $version
    $code = & $repair @()
    $left = Get-TestCopy
    Test-That 'a repair ends 0 and leaves the install as it was' ($code -eq 0 -and $left -eq $installed) "$code $left"
    $answer = Wait-Answer $version
    Test-That '... answering' ($answer -eq $version) $answer

    # 6. The uninstall, as Apps & features runs it: failing, and cut short, each put back; then done, the data left. Each
    # run's copy in setup's Run folder takes itself away a moment after; setup's own copy, which Apps & features ran and
    # which waits for it, is moved out of its place, and goes as Windows next starts.
    $cached = Join-Path $data "Setup\$version\ScheduleApp-Setup.exe"
    $uninstall = { param([string[]]$Extra) Invoke-Uninstall $Extra }
    Test-Failing 'an uninstall' $uninstall @('remove aside') $installed $version
    Test-PowerCut 'an uninstall' $uninstall @('remove aside') $installed $version
    $code = & $uninstall @()
    $left = Get-TestCopy
    Test-That 'the uninstall ends 0 and leaves the data alone' ($code -eq 0 -and $left -eq 'service:False folder:False staged:False aside:False key:True entry:False shown: rules:0 database:True clocks:0 role:True task:False') "$code $left"
    Start-Sleep -Seconds 8
    $runLeft = @(Get-ChildItem -LiteralPath (Join-Path $data 'Setup\Run') -File -ErrorAction SilentlyContinue).Count
    $cachedLeft = Test-Path -LiteralPath $cached
    Test-That '... its copies in the Run folder gone a moment after, and setup''s own copy gone' ($runLeft -eq 0 -and -not $cachedLeft) "Run folder copies left: $runLeft, own copy left: $cachedLeft"
}

# The shop's ScheduleApp Server, as it was.
$after = Get-Shop
Test-That 'the shop''s ScheduleApp Server is as it was' ($after -eq $shop) $after

# What the uninstall leaves, as it leaves the shop's data, taken away for a test copy, and checked gone.
$problems = @(Remove-Leftovers)
$left = Get-TestCopy
$files = @(Get-ChildItem -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notlike (Join-Path $data 'Setup\Logs*') -and $_.FullName -ne (Join-Path $data 'Setup') })
Test-That 'the test copy''s leftovers are taken away, setup''s logs alone staying' ($left -eq $nothing -and $files.Count -eq 0 -and $problems.Count -eq 0) "$left $($files.FullName -join ', ') $($problems -join '; ')"

$failed = @($results | Where-Object { $_ -like 'FAIL*' }).Count
Write-Host "`n$($results.Count - $failed) passed, $failed failed. Setup's logs are in $data\Setup\Logs."
exit $(if ($failed) { 1 } else { 0 })
