# Each fixture is a new visible graphical process. Rotate fleet order across repeats to spread thermal drift.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Player,
    [ValidateRange(1,12)][int]$Repeats=3,
    [switch]$CompareRvo,
    [switch]$DisableRvo,
    [switch]$Markers
)
$ErrorActionPreference='Stop'
if($CompareRvo -and $DisableRvo){ throw 'Choose either -CompareRvo or -DisableRvo.' }
$exe=Get-Item -LiteralPath $Player
$root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$output=Join-Path $root ('Builds/FleetScaleRuns/'+(Get-Date -Format 'yyyyMMdd-HHmmss-ffff'))
$null=New-Item -ItemType Directory -Path $output
$assembly=Join-Path $exe.DirectoryName ($exe.BaseName+'_Data/Managed/Assembly-CSharp.dll')
$dllHash=(Get-FileHash -LiteralPath $assembly).Hash
$rows=@()
Write-Output $output
for($repeat=0; $repeat -lt $Repeats; $repeat++){
    for($i=0; $i -lt 3; $i++){
        $size=@(1,5,10)[($i+$repeat)%3]
        $modes = if(!$CompareRvo){ @(!$DisableRvo) } elseif(($repeat+$i)%2 -eq 0){ @($false,$true) } else { @($true,$false) }
        foreach($rvo in $modes){
        $label="round-$($repeat+1)-$size-v-$size-rvo-$rvo"
        $json=Join-Path $output "$label.json"
        $log=Join-Path $output "$label.log"
        $argsList=@('-force-d3d11','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-screen-quality','PC','-fleet-scale-report',('"' + $json + '"'),'-fleet-scale-side',$size,'-logFile',('"' + $log + '"'))
        if(!$rvo){ $argsList+='-no-fleet-rvo' }
        if($Markers){ $argsList+='-fleet-scale-markers' }
        $proc=Start-Process -FilePath $exe.FullName -ArgumentList $argsList -PassThru
        try {
            if(-not $proc.WaitForExit(150000)){
                $proc.Kill()
                throw "Timeout: $label. See $log"
            }
            if($proc.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $json)){throw "Failed $label. See $log and $json"}
        } finally { $proc.Dispose() }
        $r=Get-Content -Raw -Encoding utf8 -LiteralPath $json|ConvertFrom-Json
        if($r.version -ne 1 -or $r.perSide -ne $size -or [bool]$r.fleetRvo -ne $rvo -or $r.status -ne 'passed' -or
            $r.frames.Count -lt 10 -or $r.sampleSeconds -lt 22 -or $r.blueMinimum -ne $size -or $r.redMinimum -ne $size -or $r.visibleMinimum -ne 2*$size -or
            $r.quality -ne 'PC' -or $r.graphics -ne 'Direct3D11' -or $r.width -ne 1280 -or $r.height -ne 720 -or -not $r.windowed){
            throw "Conditions differ in $json"
        }
        $row=[ordered]@{trial=$repeat+1;side=$size;frames=$r.frames.Count;spawnMs=$r.deploymentMs;
            p50=$r.p50;p95=$r.p95;p99=$r.p99;max=$r.maxMs;over60Pct=100.0*$r.overBudget/$r.frames.Count;
            meanMs=1000.0*$r.sampleSeconds/$r.frames.Count;visibleMin=$r.visibleMinimum;damaged=$r.damagedModules;
            fixedSteps=$r.fixedSteps;displaced=$r.meanDisplacement;rvo=$rvo;pairs=$r.rvoPairs;corrections=$r.rvoCorrections}
        $rows+=([pscustomobject]$row)
        [ordered]@{player=$exe.FullName;assemblyHash=$dllHash;gpu=$r.gpu;cpu=$r.cpu;runs=$rows} | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 -LiteralPath (Join-Path $output 'summary.json')
        Write-Output "$label  frames=$($r.frames.Count)  p95=$($r.p95) ms  slow=$($row.over60Pct)%"
        }
    }
}
