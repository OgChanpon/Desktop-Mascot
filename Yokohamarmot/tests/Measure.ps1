param(
    [ValidateRange(5,3600)][int]$Seconds=60,
    [string]$Label='idle'
)
$ErrorActionPreference='Stop'
$instances=@(Get-Process -Name Yokohamarmot)
if ($instances.Count -ne 1) { throw 'Run exactly one instance.' }
$p=$instances[0]
$version=$p.MainModule.FileVersionInfo.FileVersion
$cpu=$p.TotalProcessorTime.TotalSeconds
$watch=[Diagnostics.Stopwatch]::StartNew()
$ws=0.0
$privateBytes=0.0
for ($i=0; $i -lt $Seconds; $i++) {
    Start-Sleep -Seconds 1
    $p.Refresh()
    if ($p.HasExited) { throw 'Mascot exited before measurement finished.' }
    $ws+=$p.WorkingSet64
    $privateBytes+=$p.PrivateMemorySize64
}
$elapsed=$watch.Elapsed.TotalSeconds
$result=[pscustomobject]@{
    Date=(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    Version=$version
    Label=$Label
    Seconds=[Math]::Round($elapsed,2)
    CpuPercent=[Math]::Round(100*($p.TotalProcessorTime.TotalSeconds-$cpu)/$elapsed/[Environment]::ProcessorCount,4)
    MeanWorkingSetMiB=[Math]::Round($ws/$Seconds/1MB,2)
    MeanPrivateMiB=[Math]::Round($privateBytes/$Seconds/1MB,2)
}
$result | Export-Csv -Path (Join-Path $PSScriptRoot 'measure.csv') -Append -NoTypeInformation -Encoding UTF8
$result
