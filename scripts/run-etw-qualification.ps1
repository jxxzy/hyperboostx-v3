<#
.SYNOPSIS
  Fase 9 — Elevated live-game DXGI ETW / PresentMon qualification runner (BLK-ETW-002).
.DESCRIPTION
  Verifies Administrator elevation, validates target DirectX game PID + StartTime,
  captures >=10s of real frame/present events via allowlisted signed PresentMon (or hbx.exe),
  parses FPS, avg frametime, 1% low, 0.1% low, dropped/invalid samples, rejects PID reuse
  or invalid output, and writes reproducible evidence to docs/evidence/etw/ AND evidence/BLK-ETW-002/.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$ProcessName,
    [int]$Seconds = 15,
    [switch]$CaptureEtl
)
$ErrorActionPreference = 'Stop'
if ($Seconds -lt 10) { throw "BLK-ETW-002 requires at least 10 seconds of live capture (got $Seconds)." }
$root = Split-Path -Parent $PSScriptRoot

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "BLK-ETW-002 requires Administrator elevation (IsAdministrator=False). Start an elevated PowerShell and re-run."
}

$cleanName = $ProcessName -replace '\.exe$', ''
$proc = Get-Process -Name $cleanName -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $proc) { throw "Target DirectX game process '$ProcessName' is not running. Launch the real game first." }

$pidBefore = $proc.Id
$startBefore = $proc.StartTime.ToUniversalTime().Ticks
$exePath = $proc.MainModule.FileName
$exeSha256 = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$exeVersion = (Get-Item -LiteralPath $exePath).VersionInfo.FileVersion
$gpu = Get-CimInstance Win32_VideoController | Select-Object -First 1 Name, DriverVersion, AdapterCompatibility

$evBlkDir = Join-Path $root 'evidence\BLK-ETW-002'
$evDocDir = Join-Path $root 'docs\evidence\etw'
New-Item -ItemType Directory -Force -Path $evBlkDir, $evDocDir | Out-Null

# Execute core capture script into evidence/BLK-ETW-002
$capArgs = @{ ProcessName = $ProcessName; Seconds = $Seconds; EvidenceDir = $evBlkDir }
if ($CaptureEtl) { $capArgs['CaptureEtl'] = $true }
& (Join-Path $PSScriptRoot 'capture-etw-game.ps1') @capArgs

# Verify PID/StartTime did not change (no PID reuse / process replacement)
$procAfter = Get-Process -Id $pidBefore -ErrorAction SilentlyContinue
if (-not $procAfter -or $procAfter.StartTime.ToUniversalTime().Ticks -ne $startBefore) {
    throw "Target process exited or PID was reused during capture (expected PID=$pidBefore, StartTicks=$startBefore)."
}

# Parse real CSV frame times into FPS / Avg / 1% Low / 0.1% Low / invalid counts
$csvPath = Join-Path $evBlkDir 'presentmon.csv'
$rows = Import-Csv -LiteralPath $csvPath
$frametimes = [System.Collections.Generic.List[double]]::new()
$droppedOrInvalid = 0
foreach ($r in $rows) {
    $raw = if ($null -ne $r.MsBetweenPresents) { $r.MsBetweenPresents } elseif ($null -ne $r.FrameTime) { $r.FrameTime } else { $null }
    [double]$val = 0
    if ([double]::TryParse([string]$raw, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$val) -and $val -gt 0 -and $val -lt 5000) {
        $frametimes.Add($val)
    } else {
        $droppedOrInvalid++
    }
}
if ($frametimes.Count -lt 60) {
    throw "Insufficient valid frame samples parsed ($($frametimes.Count) < 60)."
}
$sorted = $frametimes | Sort-Object
$avgMs = ($frametimes | Measure-Object -Average).Average
$avgFps = if ($avgMs -gt 0) { 1000.0 / $avgMs } else { 0 }
$p99Idx = [Math]::Min($sorted.Count - 1, [int][Math]::Floor($sorted.Count * 0.99))
$p999Idx = [Math]::Min($sorted.Count - 1, [int][Math]::Floor($sorted.Count * 0.999))
$onePctLow = if ($sorted[$p99Idx] -gt 0) { 1000.0 / $sorted[$p99Idx] } else { 0 }
$pointOnePctLow = if ($sorted[$p999Idx] -gt 0) { 1000.0 / $sorted[$p999Idx] } else { 0 }

$parsed = [ordered]@{
    blockerId = 'BLK-ETW-002'
    capturedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    isAdministrator = $isAdmin
    provider = 'PresentMon / Microsoft-Windows-DXGI ETW'
    processName = $proc.ProcessName
    pid = $pidBefore
    startTimeUtcTicks = $startBefore
    executableVersion = $exeVersion
    executableSha256 = $exeSha256
    gpuName = $gpu.Name
    gpuDriverVersion = $gpu.DriverVersion
    validSamples = $frametimes.Count
    droppedOrInvalidSamples = $droppedOrInvalid
    averageFrameTimeMs = [Math]::Round($avgMs, 3)
    averageFps = [Math]::Round($avgFps, 2)
    onePercentLowFps = [Math]::Round($onePctLow, 2)
    pointOnePercentLowFps = [Math]::Round($pointOnePctLow, 2)
}
$parsedJson = $parsed | ConvertTo-Json -Depth 4
$parsedJson | Set-Content -LiteralPath (Join-Path $evBlkDir 'parsed-metrics.json') -Encoding UTF8
$parsedJson | Set-Content -LiteralPath (Join-Path $evDocDir 'etw-qualification-latest.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $evBlkDir 'capture-metadata.json') -Destination (Join-Path $evDocDir 'capture-metadata.json') -Force
Write-Host "BLK-ETW-002 qualification complete: AvgFPS=$($parsed.averageFps), 1%Low=$($parsed.onePercentLowFps), 0.1%Low=$($parsed.pointOnePercentLowFps), Samples=$($parsed.validSamples)"
