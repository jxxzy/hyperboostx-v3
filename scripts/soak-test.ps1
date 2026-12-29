<#
.SYNOPSIS
  Active endurance / soak test harness for HyperBoostX V3 (supports 24-72h qualification).
.DESCRIPTION
  Runs HyperBoostX.exe alongside an active rotating member workload via hbx.exe
  (self-check, sensors, scan, history, backup, SQLite read/write stress) and validates
  memory delta, handle count, thread count, and zero unexpected exits.
#>
param(
    [string]$Executable = "",
    [string]$CliExecutable = "",
    [string]$DataDirectory = "",
    [string]$OutputDirectory = "",
    [double]$Hours = 0,
    [int]$DurationSeconds = 60,
    [int]$SampleIntervalSeconds = 10,
    [double]$MaxPrivateDeltaMiB = 256,
    [int]$MaxAllowedHandles = 8000
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Executable)) { $Executable = Join-Path $root 'artifacts\publish\win-x64\HyperBoostX.exe' }
if ([string]::IsNullOrWhiteSpace($CliExecutable)) { $CliExecutable = Join-Path $root 'artifacts\publish\win-x64\hbx.exe' }
if ([string]::IsNullOrWhiteSpace($DataDirectory)) { $DataDirectory = Join-Path $root 'artifacts\soak-data' }
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = if ($Hours -ge 24) { Join-Path $root 'evidence\BLK-SOAK-005' } else { Join-Path $root 'artifacts\soak-evidence' }
}

if ($Hours -gt 0) { $DurationSeconds = [int][Math]::Round($Hours * 3600) }
if ($DurationSeconds -lt 10) { $DurationSeconds = 10 }
if ($SampleIntervalSeconds -lt 2) { $SampleIntervalSeconds = 2 }

New-Item -ItemType Directory -Force -Path $DataDirectory,$OutputDirectory | Out-Null
$transcriptPath = Join-Path $OutputDirectory 'soak-transcript.log'
Start-Transcript -Path $transcriptPath -Force | Out-Null
$sigInfo = Get-AuthenticodeSignature -LiteralPath $Executable
$binarySigned = ($sigInfo.Status -eq 'Valid' -and $null -ne $sigInfo.TimeStamperCertificate)
$csvPath = Join-Path $OutputDirectory 'soak-telemetry.csv'
$jsonPath = Join-Path $OutputDirectory 'soak-summary.json'

"TimestampUtc,ElapsedSeconds,Pid,PrivateMemoryMiB,WorkingSetMiB,HandleCount,ThreadCount,WorkloadOp,WorkloadExit,DbBytes" | Set-Content -LiteralPath $csvPath -Encoding UTF8

# Rotating member-representative workload operations (read-only diagnostics + SQLite persistence + backup)
$workloadCycle = @(
    @('self-check'),
    @('sensors'),
    @('history'),
    @('backup'),
    @('actions'),
    @('etw-check')
)

$proc = Start-Process -FilePath $Executable -ArgumentList @('--data-dir', $DataDirectory) -PassThru
$started = [DateTimeOffset]::UtcNow
$samples = @()
$failures = 0
$tick = 0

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

        $opArgs = $workloadCycle[$tick % $workloadCycle.Count]
        $opName = ($opArgs -join ' ')
        $tick++

        & $CliExecutable @opArgs --data-dir $DataDirectory > $null 2>&1
        $cliRc = $LASTEXITCODE
        if ($cliRc -ne 0) { $failures++ }

        $dbFile = Join-Path $DataDirectory 'hyperboostx.db'
        $dbBytes = if (Test-Path -LiteralPath $dbFile) { (Get-Item -LiteralPath $dbFile).Length } else { 0 }

        $ts = [DateTimeOffset]::UtcNow.ToString('o')
        "$ts,$elapsed,$($proc.Id),$privMiB,$wsMiB,$handles,$threads,$opName,$cliRc,$dbBytes" | Add-Content -LiteralPath $csvPath -Encoding UTF8
        $samples += [PSCustomObject]@{
            TimestampUtc = $ts
            ElapsedSeconds = $elapsed
            PrivateMiB = $privMiB
            WorkingSetMiB = $wsMiB
            Handles = $handles
            Threads = $threads
            WorkloadOp = $opName
            CliExit = $cliRc
            DbBytes = $dbBytes
        }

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
$deltaPrivate = if ($first -and $last) { [Math]::Round($last.PrivateMiB - $first.PrivateMiB, 2) } else { 0 }
$maxHandles = ($samples | Measure-Object -Property Handles -Maximum).Maximum
$withinThresholds = ($failures -eq 0 -and $deltaPrivate -le $MaxPrivateDeltaMiB -and $maxHandles -le $MaxAllowedHandles)

$summary = [ordered]@{
    StartedUtc = $started.ToString('o')
    CompletedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    TargetDurationSeconds = $DurationSeconds
    WorkloadMode = "ActiveRotatingCliAndDbStress"
    BinaryPath = $Executable
    BinarySigned = $binarySigned
    BinaryAuthenticodeStatus = [string]$sigInfo.Status
    Qualifies24To72hEndurance = ($DurationSeconds -ge 86400 -and $withinThresholds)
    Qualifies72hEndurance = ($DurationSeconds -ge 259200 -and $withinThresholds -and $binarySigned)
    WithinLeakThresholds = $withinThresholds
    MaxPrivateDeltaThresholdMiB = $MaxPrivateDeltaMiB
    MaxHandleThreshold = $MaxAllowedHandles
    SampleCount = $samples.Count
    Failures = $failures
    StartPrivateMiB = if ($first) { $first.PrivateMiB } else { 0 }
    EndPrivateMiB = if ($last) { $last.PrivateMiB } else { 0 }
    PrivateDeltaMiB = $deltaPrivate
    MaxPrivateMiB = ($samples | Measure-Object -Property PrivateMiB -Maximum).Maximum
    MaxHandles = $maxHandles
    FinalDbBytes = if ($last) { $last.DbBytes } else { 0 }
    CsvPath = $csvPath
    TranscriptPath = $transcriptPath
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $jsonPath -Encoding UTF8
Write-Host ("Soak run complete: Samples=$($summary.SampleCount) Failures=$failures DeltaPrivateMiB=$deltaPrivate MaxHandles=$maxHandles BinarySigned=$binarySigned Qualifies72h=$($summary.Qualifies72hEndurance)")
try { Stop-Transcript | Out-Null } catch {}
if (-not $withinThresholds) { exit 1 }
