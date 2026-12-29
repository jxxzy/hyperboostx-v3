<#
.SYNOPSIS
  Elevated live-game DXGI ETW / PresentMon evidence collector for BLK-ETW-002.
.DESCRIPTION
  Requires Administrator elevation and a legally installed running DirectX game process.
  Captures real frame/present events via allowlisted signed PresentMon (or hbx.exe frame-timing)
  plus optional WPR .etl trace, validates non-empty frame events, and writes evidence/BLK-ETW-002/.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$ProcessName,
    [int]$Seconds = 15,
    [switch]$CaptureEtl,
    [string]$EvidenceDir = ""
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root 'evidence\BLK-ETW-002' }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "BLK-ETW-002 requires an Administrator PowerShell session (IsAdministrator=False). Start PowerShell elevated and re-run."
}

$cleanName = $ProcessName -replace '\.exe$', ''
$targetProc = Get-Process -Name $cleanName -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $targetProc) {
    throw "No running process matching '$ProcessName' was found. Launch the real DirectX game first, then re-run."
}
$exePath = $targetProc.MainModule.FileName
$exeHash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$exeVer = (Get-Item -LiteralPath $exePath).VersionInfo.FileVersion
$gpu = Get-CimInstance Win32_VideoController | Select-Object -First 1 Name, DriverVersion, AdapterCompatibility

New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null
$csvPath = Join-Path $EvidenceDir 'presentmon.csv'
$etlPath = Join-Path $EvidenceDir 'dxgi-capture.etl'
$metaPath = Join-Path $EvidenceDir 'capture-metadata.json'
$startedUtc = [DateTimeOffset]::UtcNow

# Locate allowlisted signed PresentMon under Program Files only (never arbitrary PATH)
$pmCandidates = @(
    'C:\Program Files\Intel\PresentMon\PresentMon.exe',
    'C:\Program Files\NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe'
) | Where-Object { Test-Path -LiteralPath $_ }

$pmExe = $null
foreach ($cand in $pmCandidates) {
    $sig = Get-AuthenticodeSignature -LiteralPath $cand
    if ($sig.Status -eq 'Valid') { $pmExe = $cand; break }
}

$cmdUsed = ""
if ($CaptureEtl) {
    & wpr.exe -start GPU -filemode | Out-Null
}

try {
    if ($pmExe) {
        $cmdUsed = "`"$pmExe`" --process_id $($targetProc.Id) --output_file `"$csvPath`" --timed $Seconds --terminate_after_timed --no_console_stats"
        & $pmExe --process_id $targetProc.Id --output_file $csvPath --timed $Seconds --terminate_after_timed --no_console_stats
    } else {
        $cli = Join-Path $root 'artifacts\publish\win-x64\hbx.exe'
        $cmdUsed = "`"$cli`" frame-timing --capture --pid $($targetProc.Id) --seconds $Seconds"
        & $cli frame-timing --capture --pid $targetProc.Id --seconds $Seconds | Set-Content -LiteralPath (Join-Path $EvidenceDir 'hbx-frame-timing.json') -Encoding UTF8
    }
}
finally {
    if ($CaptureEtl) {
        & wpr.exe -stop $etlPath | Out-Null
    }
}

$completedUtc = [DateTimeOffset]::UtcNow
$csvLines = if (Test-Path -LiteralPath $csvPath) { @(Get-Content -LiteralPath $csvPath) } else { @() }
$header = if ($csvLines.Count -gt 0) { $csvLines[0] } else { "" }
$frameRows = [Math]::Max(0, $csvLines.Count - 1)
$hasMetrics = ($header -match 'MsBetweenPresents|FrameTime') -and ($header -match 'PresentMode')

$meta = [ordered]@{
    blockerId = 'BLK-ETW-002'
    isAdministrator = $isAdmin
    gameProcessName = $targetProc.ProcessName
    gamePid = $targetProc.Id
    gameExecutablePath = $exePath
    gameExecutableVersion = $exeVer
    gameExeSha256 = $exeHash
    gpuName = $gpu.Name
    gpuDriverVersion = $gpu.DriverVersion
    captureTool = if ($pmExe) { $pmExe } else { 'hbx.exe frame-timing' }
    commandLine = $cmdUsed
    startedUtc = $startedUtc.ToString('o')
    completedUtc = $completedUtc.ToString('o')
    durationSeconds = $Seconds
    csvPath = $csvPath
    etlPath = if (Test-Path -LiteralPath $etlPath) { $etlPath } else { $null }
    csvHeader = $header
    frameEventCount = $frameRows
    hasRequiredColumns = $hasMetrics
}
$meta | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $metaPath -Encoding UTF8

if (-not $hasMetrics -or $frameRows -lt 60) {
    throw "BLK-ETW-002 capture did not produce >=60 valid PresentMon frame events with PresentMode/MsBetweenPresents (got $frameRows rows)."
}
Write-Host "BLK-ETW-002 evidence captured successfully ($frameRows frames) at $EvidenceDir"
