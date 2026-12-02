# Run from PowerShell on the target Windows machine. Each run starts a fresh graphical Player.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Player,
    [ValidateRange(1, 20)][int]$Runs = 3,
    [ValidateRange(30, 900)][int]$Seconds = 45,
    [switch]$Meridian,
    [switch]$LegacyOverlap,
    [switch]$Markers,
    [switch]$DisableRvo
)

$ErrorActionPreference = 'Stop'
$playerFile = Get-Item -LiteralPath $Player
$playerData = Join-Path $playerFile.DirectoryName "$($playerFile.BaseName)_Data"
$assembly = Join-Path $playerData 'Managed/Assembly-CSharp.dll'
$assemblyHash = (Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash
$buildGuid = (Get-Content -LiteralPath (Join-Path $playerData 'boot.config') | Select-String '^build-guid=(.+)$').Matches.Groups[1].Value
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$output = Join-Path $root ('Builds/SiegeBaselineRuns/' + (Get-Date -Format 'yyyyMMdd-HHmmss-ffff'))
New-Item -ItemType Directory -Path $output | Out-Null
Write-Output "Run directory: $output"

$rows = @(for ($run = 1; $run -le $Runs; $run++) {
    $json = Join-Path $output "run-$run.json"
    $log = Join-Path $output "run-$run.log"
    $arguments = @('-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '1280',
        '-screen-height', '720', '-screen-quality', 'PC', '-siege-gameplay-example', '0',
        '-siege-gameplay-soak', '-siege-gameplay-benchmark', '-siege-gameplay-seconds', $Seconds,
        '-siege-gameplay-report', ('"' + $json + '"'), '-logFile', ('"' + $log + '"'))
    if ($Meridian) { $arguments += '-siege-meridian' }
    if ($LegacyOverlap) { $arguments += '-legacy-navigation-overlap' }
    if ($Markers) { $arguments += '-siege-gameplay-markers' }
    if ($DisableRvo) { $arguments += '-no-fleet-rvo' }
    $process = Start-Process -FilePath $playerFile.FullName -ArgumentList $arguments -PassThru
    try {
        if (-not $process.WaitForExit(($Seconds + 330) * 1000)) {
            $process.Kill()
            throw "Run $run timed out. See $log"
        }
        if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $json)) {
            throw "Run $run failed with exit code $($process.ExitCode). See $log and $json"
        }
    } finally {
        $process.Dispose()
    }

    $report = Get-Content -LiteralPath $json -Raw -Encoding UTF8 | ConvertFrom-Json
    $version = if ($Meridian) { 2 } else { 1 }
    if ($report.benchmarkVersion -ne $version -or $report.status -ne 'passed' -or $report.phase -ne 'complete' -or
        $report.outcome -ne 'natural-duration-reached' -or $report.frames -le 0 -or
        $report.width -ne 1280 -or $report.height -ne 720 -or $report.graphics -ne 'Direct3D11' -or
        -not $report.windowed -or $report.quality -ne 'PC') {
        throw "Run $run did not complete the requested scenario and display settings. See $json"
    }
    if ($Meridian -and ($report.scenario -ne 'Meridian Airworks' -or $report.defenders -lt 1 -or
        $report.overlapBroadPhase -eq [bool]$LegacyOverlap)) {
        throw "Run $run used the wrong Meridian fixture or overlap mode. See $json"
    }
    if ([bool]$report.fleetRvo -eq [bool]$DisableRvo) {
        throw "Run $run used the wrong fleet RVO mode. See $json"
    }
    $overlap = @($report.timings | Where-Object name -eq 'HY.Navigation.OverlapEscape')
    if ($Markers -and (!$report.combatFixedSteps -or !$overlap[0].available -or !$overlap[0].calls)) {
        throw "Run $run did not collect requested development markers. See $json"
    }
    $combat = @($report.samples | Where-Object { $_.phase -eq 'Battle' })
    if ($combat.Count -eq 0 -or ($combat | Measure-Object registeredAttackers -Maximum).Maximum -lt 1) {
        throw "Run $run did not sample active enemies. See $json"
    }
    [pscustomobject]@{
        run = $run
        scenario = $report.scenario
        defenders = $report.defenders
        fleetRvo = $report.fleetRvo
        overlapBroadPhase = $report.overlapBroadPhase
        overlapMsPerFixedStep = if ($Markers) { $overlap[0].totalMs / $report.combatFixedSteps }
        gpu = $report.gpu
        randomSeed = $report.randomSeed
        spawnSeed = $report.spawnSeed
        cameraPosition = $report.cameraPosition
        cameraEuler = $report.cameraEuler
        frames = $report.frames
        medianMs = $report.medianMs
        p95Ms = $report.p95Ms
        p99Ms = $report.p99Ms
        maxMs = $report.maxMs
        slowestFrameCombatSeconds = $report.slowestFrameCombatSeconds
        over16_67ms = $report.framesOver60FpsBudget
        peakUnitsInBattle = ($combat | Measure-Object units -Maximum).Maximum
        peakRegisteredAttackers = ($combat | Measure-Object registeredAttackers -Maximum).Maximum
        initialBaseBlocks = $report.samples[0].blocks
        finalBaseBlocks = $report.samples[-1].blocks
        wavesCompleted = $report.completedWaves
    }
})
$summary = [ordered]@{ player = $playerFile.FullName; buildGuid = $buildGuid; gameplayAssemblySha256 = $assemblyHash
    secondsRequested = $Seconds; runs = $rows }
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding UTF8
$rows | Format-Table run, frames, medianMs, p95Ms, p99Ms, maxMs, over16_67ms, peakUnitsInBattle -AutoSize
