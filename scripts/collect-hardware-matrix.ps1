<#
.SYNOPSIS
  Hardware, Power Mode, Multi-DPI & UIA 98/98 evidence collector for BLK-HW-004.
.DESCRIPTION
  Runs strictly read-only hardware/sensor/GPU/DPI/CLI diagnostics on the current physical
  device and writes structured evidence into evidence/BLK-HW-004/<DeviceKey>/.
#>
param(
    [string]$DeviceKey = "",
    [string]$PowerMode = "",
    [int]$DpiPercent = 0,
    [string]$EvidenceRoot = ""
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($EvidenceRoot)) { $EvidenceRoot = Join-Path $root 'evidence\BLK-HW-004' }

$gpus = @(Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion, AdapterCompatibility, PNPDeviceID)
$cpus = @(Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors)
$bats = @(Get-CimInstance Win32_Battery | Select-Object Name, BatteryStatus, EstimatedChargeRemaining)
$primaryGpu = ($gpus | Select-Object -First 1)

if ([string]::IsNullOrWhiteSpace($DeviceKey)) {
    $slug = (($primaryGpu.Name -replace '[^A-Za-z0-9]+', '-').Trim('-')).ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($slug)) { $slug = 'unknown-device' }
    $DeviceKey = $slug
}
if ([string]::IsNullOrWhiteSpace($PowerMode)) {
    $PowerMode = if ($bats.Count -eq 0) { 'AC' } elseif ($bats[0].BatteryStatus -eq 2) { 'AC' } else { 'Battery' }
}
if ($DpiPercent -le 0) {
    try {
        Add-Type -AssemblyName System.Drawing
        $g = [System.Drawing.Graphics]::FromHwnd([IntPtr]::Zero)
        $DpiPercent = [int][Math]::Round(($g.DpiX / 96.0) * 100.0)
        $g.Dispose()
    } catch { $DpiPercent = 100 }
}

$outDir = Join-Path $EvidenceRoot $DeviceKey
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$cli = Join-Path $root 'artifacts\publish\win-x64\hbx.exe'
$dataDir = Join-Path $root ('artifacts\hw-matrix-data-' + $DeviceKey)
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null

$cliResults = [ordered]@{}
foreach ($cmd in @('self-check', 'sensors', 'nvml', 'adlx', 'audio-midi', 'etw-check')) {
    $outFile = Join-Path $outDir "$cmd.json"
    & $cli $cmd --data-dir $dataDir | Set-Content -LiteralPath $outFile -Encoding UTF8
    $cliResults[$cmd] = ($LASTEXITCODE -eq 0)
}

# Copy live UIA 98/98 evidence if present
$uiaSrc = Join-Path $root 'docs\evidence\dpi-accessibility-uia-audit.json'
$uiaSummary = $null
if (Test-Path -LiteralPath $uiaSrc) {
    Copy-Item -LiteralPath $uiaSrc -Destination (Join-Path $outDir 'uia-audit.json') -Force
    try { $uiaSummary = Get-Content -LiteralPath $uiaSrc -Raw | ConvertFrom-Json } catch {}
}

$inventory = [ordered]@{
    blockerId = 'BLK-HW-004'
    deviceKey = $DeviceKey
    capturedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    osVersion = [Environment]::OSVersion.VersionString
    powerMode = $PowerMode
    hasBattery = ($bats.Count -gt 0)
    batteries = $bats
    dpiPercent = $DpiPercent
    cpus = $cpus
    gpus = $gpus
    cliChecks = $cliResults
    uiaAuditCopied = ($null -ne $uiaSummary)
    binarySigned = ((Get-AuthenticodeSignature -LiteralPath $cli).Status -eq 'Valid')
}
$inventory | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $outDir 'device-inventory.json') -Encoding UTF8
Write-Host "Collected BLK-HW-004 device evidence for '$DeviceKey' (Power=$PowerMode, DPI=$DpiPercent%) -> $outDir"
