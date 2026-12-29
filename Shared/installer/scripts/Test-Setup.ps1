<#
.SYNOPSIS
    Tries setup for real on this PC, on a test copy of the app beside the shop's: a first install
    with its API (where it has one), an update, a repair and an uninstall, each failing and cut short by a power cut at points across
    it, then done, checking each time what the test copy has.

.DESCRIPTION
    Run it in an administrator PowerShell, as the Windows user whose pgpass.conf has the app's role's password,
    after scripts\Build-Installer.ps1: it uses the newest artifacts\installer\<App>-Setup-*.exe, or -Setup. The
    test copy is setup's --test-instance: Program Files\<App>-<Name>, its API's service
    on a port of its own (app.psd1's TestPort), reading as <role>_reader_<name>, the database tinapayan_setup<name>,
    its own registry key, Apps & features entry, firewall rule, data folder and recovery task. It shares the shop's
    role, whose password setup never changes where the role is there.

    After each run it reads what the test copy has (its service, folders, registry key, entry and the version it shows,
    firewall rule, database and the sections in it, reader role, recovery task) and compares it with what it
    should be: what was there before, after a failure or a power cut put back; the install, after one that's done. It
    reads setup's log, not what it shows, which wraps. Each kind of run is failed only at points it reaches: a run armed
    where it never goes is put back and ends 87, which is checked too. A failed update, repair or uninstall must leave the
    test copy's API answering as before.

    The update is the same setup over the test copy, its Apps & features entry made to say 1.0.0: setup takes it for an
    older install and updates it, its section of the database copied aside and brought up, its files set aside, as for a
    new version. A second update starts from a database the test copy has to itself, <role>_setup<name>, and moves
    the data into the shared one's copy (the repository's docs/adr/0004).

    Setup keeps the postgres password for this PC (%ProgramData%\Tinapayan\Postgres): where it isn't kept yet, it's
    taken from this Windows user's own pgpass.conf and given to setup (setup keeps it out of its log). What an earlier run
    left of the test copy (not a service or an entry: uninstall those first) is taken away first. At the end the test
    copy is uninstalled, and its database, reader role, registry key and data folder, which an uninstall leaves, taken
    away, and checked gone; setup's logs stay, in %ProgramData%\<App>-<Name>\Setup\Logs. The shop's API
    (its service and the version /status answers with) is read before and after: it must be as it was. Neither key is
    ever printed.

.PARAMETER AppFile
    What the app is: the app.psd1 of its installer folder, beside this script where setup puts both. An app's own
    scripts\Test-Setup.ps1 gives it.

.PARAMETER Setup
    The setup to try. Defaults to the newest artifacts\installer\<App>-Setup-*.exe.

.PARAMETER Name
    The test copy's name. Defaults to Test.
#>
[CmdletBinding()]
param(
    [string]$AppFile,
    [string]$Setup,
    [ValidatePattern('^[A-Za-z0-9]{1,20}$')]
    [string]$Name = 'Test'
)

$ErrorActionPreference = 'Stop'

# What the app is, for this script, which is every app's of the shop's that setup installs (the repository's docs/adr/0003).
# Not a default in param(): Windows PowerShell hasn't worked $PSScriptRoot out there when it's run with -File.
if (-not $AppFile) { $AppFile = Join-Path $PSScriptRoot 'app.psd1' }
$about = Import-PowerShellDataFile -LiteralPath $AppFile
$appName, $section, $api = $about.Name, $about.Section, $about.Api
$repo = Split-Path -Parent (Split-Path -Parent $AppFile)
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Setup changes services, the firewall and HKLM: open PowerShell as an administrator and run this again.'
}
if (-not $Setup) {
    $Setup = (Get-ChildItem (Join-Path $repo "artifacts\installer\$appName-Setup-*.exe") | Where-Object Name -NotLike '*-Offline.exe' |
        Sort-Object LastWriteTime | Select-Object -Last 1).FullName
}
if (-not $Setup -or -not (Test-Path -LiteralPath $Setup)) { throw 'No setup to try: run scripts\Build-Installer.ps1 first, or give -Setup.' }
$version = (Split-Path -Leaf $Setup) -replace "^$appName-Setup-(.+)\.exe`$", '$1'

# An app with no API has no service, firewall rule, or role that reads: every check of one is of none.
$service = if ($api) { "$($api.Service)$Name" }
$folder = Join-Path $env:ProgramFiles "$appName-$Name"
$data = Join-Path $env:ProgramData "$appName-$Name"
$key = "HKLM:\Software\$appName-$Name"
$entry = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$appName-$Name"
$task = "$appName-$Name setup recovery"
$database = "tinapayan_setup$($Name.ToLowerInvariant())"
$earlier = "$($about.Role)_setup$($Name.ToLowerInvariant())"
$reader = "$($about.Role)_reader_$($Name.ToLowerInvariant())"
$port = if ($api) { $api.TestPort }
$psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'
$ownPass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'
$keptPass = 'Tinapayan', 'TinapayanRMS', 'TinapayanMMS' | ForEach-Object { Join-Path $env:ProgramData "$_\Postgres\pgpass.conf" } |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $keptPass) { $keptPass = Join-Path $env:ProgramData 'Tinapayan\Postgres\pgpass.conf' }

# Setup writes UTF-8.
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# One value from PostgreSQL, as postgres: with the password setup keeps, or this user's own before setup keeps it.
function Get-Postgres([string]$Sql, [string]$In = 'postgres') {
    $env:PGPASSFILE = if (Test-Path -LiteralPath $keptPass) { $keptPass } else { $ownPass }
    & $psql -h localhost -U postgres -d $In --no-password -q -At -c $Sql
}

# The version the app's API answers /status with, its key read from its settings here and never shown.
function Get-Answer([int]$Port, [string]$DataFolder) {
    try {
        $apiKey = (Get-Content -LiteralPath (Join-Path $DataFolder $api.SettingsFile) -Raw | ConvertFrom-Json).($api.Folder).Key
        $answer = Invoke-RestMethod "http://localhost:$Port/api/v1/status" -Headers @{ 'X-Api-Key' = $apiKey } -TimeoutSec 5
        if ($answer.($api.VersionField)) { $answer.($api.VersionField) } else { 'an earlier version, which says none' }
    }
    catch { 'no answer' }
}

# The test copy's answer, waited for a while when one is expected: a service starts before it answers.
function Wait-Answer([string]$Expected) {
    if (-not $api) { return $Expected }
    $giveUpAt = (Get-Date).AddSeconds(60)
    do {
        $answer = Get-Answer $port (Join-Path $data $api.Folder)
        if ($answer -eq $Expected) { return $answer }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $giveUpAt)
    $answer
}

# The shop's API, which no run may touch.
function Get-Shop {
    if (-not $api) { return 'it has none' }
    "service $((Get-Service $api.Service -ErrorAction SilentlyContinue).Status), answers $(Get-Answer $api.Port (Join-Path $env:ProgramData "$appName\$($api.Folder)"))"
}

# Whether the test copy's recovery task is there. schtasks says on its error output when it isn't, which Windows
# PowerShell, with errors set to stop, takes for a failure of the script's own once redirected: read with errors let
# through here, by its exit code alone.
function Test-RecoveryTask {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        schtasks.exe /Query /TN $task *> $null
        $LASTEXITCODE -eq 0
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

# What the test copy has on this PC, in one line.
function Get-TestCopy {
    $rules = if ($api) { @(Get-NetFirewallRule -DisplayName "$appName ($Name) $($api.Title)" -ErrorAction SilentlyContinue).Count } else { 0 }
    $hasService = [bool]($api -and (Get-Service $service -ErrorAction SilentlyContinue))
    $hasDatabase = (Get-Postgres "SELECT count(*) FROM pg_database WHERE datname = '$database'") -eq '1'
    $sections = if ($hasDatabase) { (Get-Postgres "SELECT string_agg(nspname, ',' ORDER BY nspname) FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public')" $database) }
    $hasRole = (Get-Postgres "SELECT count(*) FROM pg_roles WHERE rolname = '$reader'") -eq '1'
    $readsAll = (Get-Postgres "SELECT count(*) FROM pg_auth_members WHERE roleid = 'pg_read_all_data'::regrole AND member = (SELECT oid FROM pg_roles WHERE rolname = '$reader')") -eq '1'
    $hasTask = Test-RecoveryTask
    $shown = (Get-ItemProperty -LiteralPath $entry -ErrorAction SilentlyContinue).DisplayVersion
    "service:$hasService folder:$(Test-Path $folder) staged:$(Test-Path "$folder.new") aside:$(Test-Path "$folder.rollback") " +
    "key:$(Test-Path $key) entry:$(Test-Path $entry) shown:$shown rules:$rules database:$hasDatabase sections:$sections role:$hasRole readsall:$readsAll task:$hasTask"
}

$nothing = 'service:False folder:False staged:False aside:False key:False entry:False shown: rules:0 database:False sections: role:False readsall:False task:False'
function Get-Installed([string]$Shown) {
    "service:$([bool]$api) folder:True staged:False aside:False key:True entry:True shown:$Shown rules:$(if ($api) { 1 } else { 0 }) database:True sections:$section role:$([bool]$api) readsall:False task:False"
}

# What an uninstall leaves of the test copy (its database, the one it had before, its reader role, its registry key, its data
# folder but setup's logs) taken away, and what couldn't be, said.
function Remove-Leftovers {
    $problems = @()
    foreach ($left in $database, $earlier) { $null = Get-Postgres "DROP DATABASE IF EXISTS `"$left`" WITH (FORCE)" }
    $null = Get-Postgres "DROP ROLE IF EXISTS `"$reader`""
    # Through the hive's own handle, as setup and reg.exe delete: Remove-Item opens HKLM\Software for writing too, which
    # Windows can refuse even an administrator.
    if (Test-Path -LiteralPath $key) {
        try {
            $hive = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', 'Registry64')
            try { $hive.DeleteSubKeyTree("Software\$appName-$Name", $false) } finally { $hive.Dispose() }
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

# What the last run's log says: setup writes one per run, in its own folder, the uninstall's copy too. A run that
# refused the PC before it changed anything stops the script, saying why, as nothing after it could be tried either.
function Get-LastLog {
    $log = Get-ChildItem -LiteralPath (Join-Path $data 'Setup\Logs') -Filter 'setup-*.log' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
    $text = if ($log) { Get-Content -LiteralPath $log.FullName -Raw -Encoding UTF8 } else { '' }
    if ($text.Contains('Nothing was changed')) {
        throw "Setup refused this PC before it changed anything, so nothing could be tried. Its log: $($log.FullName)"
    }
    $text
}

$results = [Collections.Generic.List[string]]::new()
function Test-That([string]$What, [bool]$Ok, [string]$Seen = '') {
    $line = "$(if ($Ok) { 'PASS' } else { 'FAIL' })  $What$(if (-not $Ok -and $Seen) { "  (saw: $Seen)" })"
    $results.Add($line)
    Write-Host $line -ForegroundColor $(if ($Ok) { 'Green' } else { 'Red' })
}

# Setup run as IT runs it, what it shows shown; its exit code returned.
function Invoke-Setup([string[]]$Arguments) {
    & $Setup @Arguments --yes --test-instance $Name | Out-Host
    $LASTEXITCODE
}

# Setup's own copy, as Apps & features runs it for an uninstall (it runs the uninstall from a copy in its Run folder).
function Invoke-Uninstall([string[]]$Arguments) {
    $cached = ((Get-ItemProperty -LiteralPath $entry).QuietUninstallString -split '"')[1]
    & $cached --uninstall --yes --test-instance $Name @Arguments | Out-Host
    $LASTEXITCODE
}

# The points an app with no API reaches: a run armed at one of the others would never get there.
function Select-Point([string[]]$Points) {
    $Points | Where-Object { $api -or $_ -notin 'reader role', 'reader let in', 'settings written', 'service started', 'api answered' }
}

# A run failing at each point: failing there, by its log (not at something else on the way), ending 1603, and leaving
# the test copy as it was, answering as it did if it did.
function Test-Failing([string]$What, [scriptblock]$Run, [string[]]$Points, [string]$Before, [string]$Answers) {
    foreach ($point in Select-Point $Points) {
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
    foreach ($point in Select-Point $Points) {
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
if (($api -and (Get-Service $service -ErrorAction SilentlyContinue)) -or (Test-Path -LiteralPath $entry) -or (Test-Path -LiteralPath (Join-Path $data 'Setup\journal.jsonl'))) {
    throw "The test copy $appName-$Name is installed, or its setup didn't finish: run `"$Setup`" --recover --test-instance $Name, then uninstall it (Settings > Apps), and run this again."
}
foreach ($problem in Remove-Leftovers) { Write-Warning "An earlier run's leftover couldn't be taken away: $problem" }

$shop = Get-Shop
$start = Get-TestCopy
Write-Host "Trying $Setup as the test copy $appName-$Name. The shop's API: $shop."
Test-That 'the test copy isn''t there to begin with' ($start -eq $nothing) $start

# 1. A first install, with its API where it has one: failing, and cut short, at points across it, each put back.
$install = { param([string[]]$Extra) Invoke-Setup (@('--database', $database) + $(if ($api) { "--$($api.Switch)" }) + $given + $Extra) }
Test-Failing 'a first install' $install @('database made', 'section made', 'reader role', 'reader let in', 'settings written', 'swap in', 'registry DatabaseName', 'service started', 'api answered') $nothing ''
$code = & $install @('--fail-after', 'swap aside')
$saidSo = (Get-LastLog).Contains('which this run never reaches')
$left = Get-TestCopy
Test-That "a first install armed to fail where it never goes ('swap aside': it has no installed files to set aside) says so, ends 87 and leaves nothing" ($saidSo -and $code -eq 87 -and $left -eq $nothing) "said so: $saidSo, $code $left"
Test-PowerCut 'a first install' $install @('section made', 'settings written', 'swap in', 'service started') $nothing ''

# 2. The install.
$code = & $install @()
$installed = Get-Installed $version
$left = Get-TestCopy
Test-That 'the install ends 0, with everything there and no recovery task' ($code -eq 0 -and $left -eq $installed) "$code $left"
$answer = Wait-Answer $version
Test-That "... and the test copy's API, where it has one, answers as $version" ($answer -eq $version) $answer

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
    Test-Failing 'an update' $update @('section dumped', 'section copied', 'swap aside', 'swap in', 'registry DatabaseName', 'service started', 'api answered') $older $version
    Test-PowerCut 'an update' $update @('section copied', 'swap aside', 'service started') $older $version
    $code = & $update @()
    $left = Get-TestCopy
    Test-That "the update ends 0, its entry saying $version, its data as it was" ($code -eq 0 -and $left -eq $installed) "$code $left"
    $answer = Wait-Answer $version
    Test-That '... answering' ($answer -eq $version) $answer

    # 4. The update that moves the data into the shared database, from one the test copy had to itself: failing, and cut
    # short, each leaving the data where it was; then done, the rows all there and the one they came from read-only.
    $count = "SELECT count(*) FROM $section.`"__EFMigrationsHistory`""
    if ($api) { Stop-Service $service }
    $null = Get-Postgres "DROP DATABASE IF EXISTS `"$earlier`" WITH (FORCE)"
    $null = Get-Postgres "CREATE DATABASE `"$earlier`" TEMPLATE `"$database`" OWNER $($about.Role)"
    $rows = Get-Postgres $count $earlier
    $null = Get-Postgres "DROP DATABASE `"$database`" WITH (FORCE)"
    Set-ItemProperty -LiteralPath $entry -Name DisplayVersion -Value '1.0.0'
    Set-ItemProperty -LiteralPath $key -Name DatabaseName -Value $earlier
    [IO.File]::WriteAllText((Join-Path $folder 'installation.ini'), "[Database]`r`nName=$earlier`r`n")
    if ($api) { [IO.File]::WriteAllText((Join-Path $folder "$($api.Folder)\installation.ini"), "[Database]`r`nName=$earlier`r`n") }
    if ($api) { Start-Service $service }
    $apart = Get-TestCopy
    Test-Failing 'the move into the shared database' $update @('database made', 'section made', 'reader let in', 'swap in', 'service started') $apart $version
    Test-PowerCut 'the move into the shared database' $update @('section made', 'swap aside', 'service started') $apart $version
    $isOpen = Get-Postgres "SELECT count(*) FROM pg_db_role_setting WHERE setdatabase = (SELECT oid FROM pg_database WHERE datname = '$earlier')"
    Test-That '... and the database it has to itself can still be written to' ($isOpen -eq '0') "$isOpen settings"
    $code = & $update @()
    $left = Get-TestCopy
    Test-That 'the move ends 0, everything there as an install has it' ($code -eq 0 -and $left -eq $installed) "$code $left"
    $moved = Get-Postgres $count $database
    $kept = Get-Postgres 'SHOW default_transaction_read_only' $earlier
    Test-That '... every row moved, and the database they came from kept read-only' ($moved -eq $rows -and $kept -eq 'on') "$moved of $rows rows, read-only $kept"
    $answer = Wait-Answer $version
    Test-That '... answering' ($answer -eq $version) $answer

    # 5. A repair: failing, put back; done.
    $repair = { param([string[]]$Extra) Invoke-Setup (@('--repair') + $Extra) }
    Test-Failing 'a repair' $repair @('swap aside', 'service started', 'api answered') $installed $version
    $code = & $repair @()
    $left = Get-TestCopy
    Test-That 'a repair ends 0 and leaves the install as it was' ($code -eq 0 -and $left -eq $installed) "$code $left"
    $answer = Wait-Answer $version
    Test-That '... answering' ($answer -eq $version) $answer

    # 6. The uninstall, as Apps & features runs it: failing, and cut short, each put back; then done, the data left. Each
    # run's copy in setup's Run folder takes itself away a moment after; setup's own copy, which Apps & features ran and
    # which waits for it, is moved out of its place, and goes as Windows next starts.
    $uninstall = { param([string[]]$Extra) Invoke-Uninstall $Extra }
    Test-Failing 'an uninstall' $uninstall @('remove aside') $installed $version
    Test-PowerCut 'an uninstall' $uninstall @('remove aside') $installed $version
    $cached = Join-Path $data "Setup\$version\$appName-Setup.exe"
    $code = & $uninstall @()
    $left = Get-TestCopy
    Test-That 'the uninstall ends 0 and leaves the data alone' ($code -eq 0 -and $left -eq "service:False folder:False staged:False aside:False key:True entry:False shown: rules:0 database:True sections:$section role:$([bool]$api) readsall:False task:False") "$code $left"
    Start-Sleep -Seconds 8
    $runLeft = @(Get-ChildItem -LiteralPath (Join-Path $data 'Setup\Run') -File -ErrorAction SilentlyContinue).Count
    $cachedLeft = Test-Path -LiteralPath $cached
    Test-That '... its copies in the Run folder gone a moment after, and setup''s own copy gone' ($runLeft -eq 0 -and -not $cachedLeft) "Run folder copies left: $runLeft, own copy left: $cachedLeft"
}

# The shop's API, as it was.
$after = Get-Shop
Test-That 'the shop''s API is as it was' ($after -eq $shop) $after

# What the uninstall leaves, as it leaves the shop's data, taken away for a test copy, and checked gone.
$problems = @(Remove-Leftovers)
$left = Get-TestCopy
$files = @(Get-ChildItem -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notlike (Join-Path $data 'Setup\Logs*') -and $_.FullName -ne (Join-Path $data 'Setup') })
Test-That 'the test copy''s leftovers are taken away, setup''s logs alone staying' ($left -eq $nothing -and $files.Count -eq 0 -and $problems.Count -eq 0) "$left $($files.FullName -join ', ') $($problems -join '; ')"

$failed = @($results | Where-Object { $_ -like 'FAIL*' }).Count
Write-Host "`n$($results.Count - $failed) passed, $failed failed. Setup's logs are in $data\Setup\Logs."
exit $(if ($failed) { 1 } else { 0 })
