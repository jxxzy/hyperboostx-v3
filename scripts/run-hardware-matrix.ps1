<#
.SYNOPSIS
  Fase 11 — Physical Hardware, Power Mode, Multi-DPI & Screen-Reader Matrix Runner (BLK-HW-004).
.DESCRIPTION
  Executes read-only hardware, GPU driver, sensor availability, battery state, display DPI,
  and accessibility evidence collection on the CURRENT physical host (NVIDIA, AMD, Intel Arc/iGPU,
  Desktop, Laptop AC, Laptop Battery) and saves structured JSON to evidence/BLK-HW-004/ and
  docs/evidence/hardware-matrix/. Never simulates unavailable vendors or hardware.
#>
param(
    [string]$DeviceKey = "",
    [ValidateSet("", "AC", "Battery")]
    [string]$PowerMode = "",
    [ValidateSet(0, 100, 125, 150, 200)]
    [int]$DpiPercent = 0,
    [ValidateSet("NotRun", "NarratorPass", "NvdaPass", "BothPass")]
    [string]$ScreenReaderAttestation = "NotRun",
    [switch]$RunUiSmoke
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$evBlkRoot = Join-Path $root 'evidence\BLK-HW-004'
$evDocRoot = Join-Path $root 'docs\evidence\hardware-matrix'
New-Item -ItemType Directory -Force -Path $evBlkRoot, $evDocRoot | Out-Null

$collectArgs = @{ EvidenceRoot = $evBlkRoot }
if (-not [string]::IsNullOrWhiteSpace($DeviceKey)) { $collectArgs['DeviceKey'] = $DeviceKey }
if (-not [string]::IsNullOrWhiteSpace($PowerMode)) { $collectArgs['PowerMode'] = $PowerMode }
if ($DpiPercent -gt 0) { $collectArgs['DpiPercent'] = $DpiPercent }
& (Join-Path $PSScriptRoot 'collect-hardware-matrix.ps1') @collectArgs

$latestInv = Get-ChildItem -LiteralPath $evBlkRoot -Recurse -Filter 'device-inventory.json' | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $latestInv) { throw "Failed to locate collected device-inventory.json." }
$invObj = Get-Content -LiteralPath $latestInv.FullName -Raw | ConvertFrom-Json

$routeSmokeStatus = 'NOT_RUN'
if ($RunUiSmoke) {
    $pubExe = Join-Path $root 'artifacts\publish\win-x64\HyperBoostX.exe'
    $smokeData = Join-Path $root ("artifacts\hw-ui-smoke-data-$($invObj.deviceKey)")
    $smokeOut = Join-Path $root ("artifacts\hw-ui-smoke-$($invObj.deviceKey)")
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'ui-smoke.ps1') -Executable $pubExe -DataDirectory $smokeData -OutputDirectory $smokeOut
    if ($LASTEXITCODE -ne 0) { throw "73-route UI smoke failed on $($invObj.deviceKey)" }
    $routeSmokeStatus = 'PASS_73_OF_73'
}

$osInfo = Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version, BuildNumber
$matrixRecord = [ordered]@{
    blockerId = 'BLK-HW-004'
    capturedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    deviceKey = $invObj.deviceKey
    osCaption = $osInfo.Caption
    osBuild = "$($osInfo.Version) (Build $($osInfo.BuildNumber))"
    powerMode = $invObj.powerMode
    hasBattery = $invObj.hasBattery
    dpiPercent = $invObj.dpiPercent
    screenReaderAttestation = $ScreenReaderAttestation
    routeSmokeStatus = $routeSmokeStatus
    binarySigned = $invObj.binarySigned
    gpus = $invObj.gpus
    cpus = $invObj.cpus
    cliChecks = $invObj.cliChecks
}
$docOut = Join-Path $evDocRoot ("$($invObj.deviceKey)-dpi$($invObj.dpiPercent)-$($invObj.powerMode.ToLowerInvariant()).json")
$matrixRecord | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $docOut -Encoding UTF8
$matrixRecord | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $latestInv.DirectoryName 'matrix-record.json') -Encoding UTF8
Write-Host "BLK-HW-004 matrix record written to $docOut (ScreenReader=$ScreenReaderAttestation, RouteSmoke=$routeSmokeStatus)"
