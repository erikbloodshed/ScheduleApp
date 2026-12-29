<#
.SYNOPSIS
    Builds the solution, then runs its test projects side by side, and says how each went.

.DESCRIPTION
    Each database project has a database of its own, so they don't get in each other's way. A project's whole output goes to
    artifacts\test-results\<project>.txt, and is shown when it fails. It ends with 1 when any did.

.PARAMETER Name
    Only these, by the layer's name: Presentation, Server. All of them without it.

.EXAMPLE
    pwsh -File scripts/Test-All.ps1 Presentation Components
#>
[CmdletBinding()]
param([Parameter(Position = 0, ValueFromRemainingArguments)][string[]]$Name)

$ErrorActionPreference = 'Stop'
$Name = @($Name -split ',' | ForEach-Object Trim | Where-Object { $_ })
$root = Split-Path -Parent $PSScriptRoot
$results = Join-Path $root 'artifacts\test-results'
New-Item -ItemType Directory -Force $results | Out-Null
$projects = Get-ChildItem (Join-Path $root 'tests') -Directory -Filter 'ScheduleApp.*.Tests' |
    Where-Object { -not $Name -or $_.Name.Split('.')[1] -in $Name }
if (-not $projects) { throw "No test project of that name in $root\tests." }

& dotnet build (Join-Path $root 'ScheduleApp.slnx') -v quiet --nologo
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$ran = $projects | ForEach-Object -Parallel {
    $output = & dotnet test --project $_.FullName --no-build 2>&1
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $using:results "$($_.Name).txt")
    [pscustomobject]@{ Project = $_.Name; Passed = $code -eq 0; Output = $output }
} -ThrottleLimit 3
$ran | Where-Object { -not $_.Passed } | ForEach-Object { $_.Output }
$ran | Sort-Object Project | Format-Table Project, Passed | Out-Host
exit [int]($ran.Passed -contains $false)
