param(
    [string]$Executable = "",
    [string]$CliExecutable = "",
    [string]$DataDirectory = "",
    [string]$OutputDirectory = "",
    [double]$Hours = 0,
    [int]$DurationSeconds = 60,
    [int]$SampleIntervalSeconds = 10
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Executable)) { $Executable = Join-Path $root 'artifacts\publish\win-x64\HyperBoostX.exe' }
if ([string]::IsNullOrWhiteSpace($CliExecutable)) { $CliExecutable = Join-Path $root 'artifacts\publish\win-x64\hbx.exe' }
if ([string]::IsNullOrWhiteSpace($DataDirectory)) { $DataDirectory = Join-Path $root 'artifacts\soak-data' }
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = Join-Path $root 'artifacts\soak-evidence' }

if ($Hours -gt 0) { $DurationSeconds = [int][Math]::Round($Hours * 3600) }
if ($DurationSeconds -lt 10) { $DurationSeconds = 10 }
if ($SampleIntervalSeconds -lt 2) { $SampleIntervalSeconds = 2 }

New-Item -ItemType Directory -Force -Path $DataDirectory,$OutputDirectory | Out-Null
$csvPath = Join-Path $OutputDirectory 'soak-telemetry.csv'
$jsonPath = Join-Path $OutputDirectory 'soak-summary.json'

"TimestampUtc,ElapsedSeconds,Pid,PrivateMemoryMiB,WorkingSetMiB,HandleCount,ThreadCount,CliSelfCheckExit" | Set-Content -LiteralPath $csvPath -Encoding UTF8

$proc = Start-Process -FilePath $Executable -ArgumentList @('--data-dir', $DataDirectory) -PassThru
$started = [DateTimeOffset]::UtcNow
$samples = @()
$failures = 0

try {
    Start-Sleep -Seconds 3
    while (([DateTimeOffset]::UtcNow - $started).TotalSeconds -lt $DurationSeconds) {
        if ($proc.HasExited) {
            $failures++
            throw "HyperBoostX.exe exited unexpectedly during soak test with code $($proc.ExitCode)."
        }
        $proc.Refresh()
        $privMiB = [Math]::Round($proc.PrivateMemorySize64 / 1MB, 2)
        $wsMiB = [Math]::Round($proc.WorkingSet64 / 1MB, 2)
        $handles = $proc.HandleCount
        $threads = $proc.Threads.Count
        $elapsed = [Math]::Round(([DateTimeOffset]::UtcNow - $started).TotalSeconds, 1)

        & $CliExecutable self-check --data-dir $DataDirectory > $null 2>&1
        $cliRc = $LASTEXITCODE
        if ($cliRc -ne 0) { $failures++ }

        $ts = [DateTimeOffset]::UtcNow.ToString('o')
        "$ts,$elapsed,$($proc.Id),$privMiB,$wsMiB,$handles,$threads,$cliRc" | Add-Content -LiteralPath $csvPath -Encoding UTF8
        $samples += [PSCustomObject]@{ TimestampUtc=$ts; ElapsedSeconds=$elapsed; PrivateMiB=$privMiB; WorkingSetMiB=$wsMiB; Handles=$handles; Threads=$threads; CliExit=$cliRc }

        $remaining = $DurationSeconds - ([DateTimeOffset]::UtcNow - $started).TotalSeconds
        if ($remaining -le 0) { break }
        Start-Sleep -Seconds ([Math]::Min($SampleIntervalSeconds, [int][Math]::Ceiling($remaining)))
    }
}
finally {
    if ($proc -and !$proc.HasExited) {
        $null = $proc.CloseMainWindow()
        if (!$proc.WaitForExit(8000)) { $proc.Kill() }
    }
}

$first = $samples | Select-Object -First 1
$last = $samples | Select-Object -Last 1
$summary = [ordered]@{
    StartedUtc = $started.ToString('o')
    CompletedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    TargetDurationSeconds = $DurationSeconds
    Qualifies24To72hEndurance = ($DurationSeconds -ge 86400 -and $failures -eq 0)
    SampleCount = $samples.Count
    Failures = $failures
    StartPrivateMiB = if ($first) { $first.PrivateMiB } else { 0 }
    EndPrivateMiB = if ($last) { $last.PrivateMiB } else { 0 }
    PrivateDeltaMiB = if ($first -and $last) { [Math]::Round($last.PrivateMiB - $first.PrivateMiB, 2) } else { 0 }
    MaxPrivateMiB = ($samples | Measure-Object -Property PrivateMiB -Maximum).Maximum
    MaxHandles = ($samples | Measure-Object -Property Handles -Maximum).Maximum
    CsvPath = $csvPath
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $jsonPath -Encoding UTF8
Write-Host ("Soak run complete: Samples=$($summary.SampleCount) Failures=$failures DeltaPrivateMiB=$($summary.PrivateDeltaMiB) Qualifies24h=$($summary.Qualifies24To72hEndurance)")
if ($failures -gt 0) { exit 1 }
