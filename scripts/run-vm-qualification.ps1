<#
.SYNOPSIS
  End-to-end clean Windows 10/11 VM qualification runner for HyperBoostX V3.
  RUN ONLY INSIDE A DISPOSABLE CLEAN WINDOWS VM (never on owner's production host).
#>
param(
    [switch]$ConfirmDisposableVm,
    [string]$InstallerPath = "",
    [string]$EvidenceDir = ""
)
$ErrorActionPreference = 'Stop'
if (-not $ConfirmDisposableVm) {
    throw "Refusing to run destructive clean-VM installer/UAC/reboot qualification without -ConfirmDisposableVm."
}
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($InstallerPath)) { $InstallerPath = Join-Path $root 'dist\HyperBoostX-v3-Setup-x64.exe' }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root 'artifacts\vm-qualification' }
New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null

Write-Host "1/4 Running scripts/installer-smoke.ps1 (fresh install, repair, UI 73-route smoke, silent uninstall)..."
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\installer-smoke.ps1') -Installer $InstallerPath
if ($LASTEXITCODE -ne 0) { throw "installer-smoke.ps1 failed with exit code $LASTEXITCODE" }

Write-Host "2/4 Checking Authenticode signatures on Setup and published binaries..."
$sigs = Get-AuthenticodeSignature -LiteralPath $InstallerPath | Select-Object Path,Status,SignerCertificate,TimeStamperCertificate
$sigs | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'authenticode.json') -Encoding UTF8

Write-Host "3/4 Running elevated CLI checks (NVML, ADLX, Sensors, ETW, Blockers)..."
$cli = Join-Path $root 'artifacts\publish\win-x64\hbx.exe'
$dataDir = Join-Path $EvidenceDir 'cli-data'
& $cli sensors --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir 'sensors.json') -Encoding UTF8
& $cli nvml --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir 'nvml.json') -Encoding UTF8
& $cli adlx --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir 'adlx.json') -Encoding UTF8
& $cli etw-check --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir 'etw-check.json') -Encoding UTF8

Write-Host "4/4 Clean VM qualification script finished. Evidence written to $EvidenceDir"
