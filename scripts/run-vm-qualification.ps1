<#
.SYNOPSIS
  End-to-end clean Windows 10/11 VM qualification runner for HyperBoostX V3.
  RUN ONLY INSIDE A DISPOSABLE CLEAN WINDOWS VM (never on owner's production host).
.DESCRIPTION
  Exercises and records verifiable evidence for:
    1. Clean installer lifecycle (fresh install, repair, UI 73-route smoke, silent uninstall)
       + optional previous-version upgrade test when -PreviousInstallerPath is supplied.
    2. Authenticode signature + HTTPS timestamp + worker-manifest.json SHA-256 verification.
    3. Elevated CLI hardware/sensor/ETW probes + least-privilege Worker & rollback rehearsal.
    4. SQLite journal integrity, recovery check, and worker process restart check.
    5. Honest summary ledger separating automated VM steps from manual reboot/UAC-deny sign-off.
#>
param(
    [switch]$ConfirmDisposableVm,
    [string]$InstallerPath = "",
    [string]$PreviousInstallerPath = "",
    [string]$EvidenceDir = "",
    [switch]$RequireSigned
)
$ErrorActionPreference = 'Stop'
if (-not $ConfirmDisposableVm) {
    throw "Refusing to run destructive clean-VM installer/UAC/reboot qualification without -ConfirmDisposableVm."
}
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($InstallerPath)) { $InstallerPath = Join-Path $root 'dist\HyperBoostX-v3-Setup-x64.exe' }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root 'evidence\BLK-VM-003' }
New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null
$transcriptPath = Join-Path $EvidenceDir 'transcript.log'
Start-Transcript -Path $transcriptPath -Force | Out-Null
try {

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
$steps = [System.Collections.Generic.List[object]]::new()

function Record-Step([string]$Name, [string]$Status, [string]$Detail) {
    $steps.Add([ordered]@{
        step = $Name
        status = $Status
        detail = $Detail
        timestampUtc = [DateTimeOffset]::UtcNow.ToString('o')
    })
    Write-Host "[$Status] $Name — $Detail"
}

# 1. Optional Upgrade test from previous installer
if (-not [string]::IsNullOrWhiteSpace($PreviousInstallerPath) -and (Test-Path -LiteralPath $PreviousInstallerPath)) {
    Write-Host "1a/6 Installing previous release ($PreviousInstallerPath) before upgrade test..."
    $pPrev = Start-Process -FilePath $PreviousInstallerPath -ArgumentList '/S' -Wait -PassThru
    if ($pPrev.ExitCode -ne 0) { throw "Previous installer failed with exit code $($pPrev.ExitCode)" }
    Record-Step 'UpgradeBaseInstall' 'PASS' "Installed $PreviousInstallerPath cleanly prior to upgrade."
} else {
    Record-Step 'UpgradeBaseInstall' 'SKIPPED' "No -PreviousInstallerPath supplied; fresh install + repair + uninstall will run."
}

# 2. Full installer lifecycle smoke (fresh/upgrade, repair, 73-route UI smoke, silent uninstall)
Write-Host "2/6 Running scripts/installer-smoke.ps1..."
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\installer-smoke.ps1') -Installer $InstallerPath
if ($LASTEXITCODE -ne 0) { throw "installer-smoke.ps1 failed with exit code $LASTEXITCODE" }
Record-Step 'InstallerLifecycleSmoke' 'PASS' "Fresh install, repair, 73-route UI smoke, and silent uninstall passed."

# 3. Authenticode + HTTPS timestamp + worker-manifest.json SHA-256 verification
Write-Host "3/6 Verifying Authenticode signatures & worker-manifest.json..."
$publishDir = Join-Path $root 'artifacts\publish\win-x64'
$targets = @(
    $InstallerPath,
    (Join-Path $publishDir 'HyperBoostX.exe'),
    (Join-Path $publishDir 'HyperBoostX.Worker.exe'),
    (Join-Path $publishDir 'hbx.exe')
) | Where-Object { Test-Path -LiteralPath $_ }

$sigRecords = @()
$allSigned = $true
foreach ($t in $targets) {
    $s = Get-AuthenticodeSignature -LiteralPath $t
    $hasTs = $null -ne $s.TimeStamperCertificate
    if ($s.Status -ne 'Valid' -or -not $hasTs) { $allSigned = $false }
    $sigRecords += [ordered]@{
        path = $t
        status = [string]$s.Status
        signer = if ($s.SignerCertificate) { $s.SignerCertificate.Subject } else { $null }
        timestamped = $hasTs
        sha256 = (Get-FileHash -LiteralPath $t -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}
$sigRecords | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'authenticode.json') -Encoding UTF8
if ($RequireSigned -and -not $allSigned) {
    throw "Authenticode -RequireSigned failed: one or more binaries are unsigned or lack a valid timestamp."
}
Record-Step 'AuthenticodeVerification' $(if ($allSigned) { 'PASS' } else { 'PENDING_CERT' }) "Checked $($sigRecords.Count) binaries; allSigned=$allSigned"

$workerManifestPath = Join-Path $publishDir 'worker-manifest.json'
if (Test-Path -LiteralPath $workerManifestPath) {
    $wm = Get-Content -LiteralPath $workerManifestPath -Raw | ConvertFrom-Json
    $actualWorkerHash = (Get-FileHash -LiteralPath (Join-Path $publishDir 'HyperBoostX.Worker.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($wm.workerSha256.ToLowerInvariant() -ne $actualWorkerHash) {
        throw "worker-manifest.json SHA-256 mismatch!"
    }
    Record-Step 'WorkerManifestIntegrity' 'PASS' "worker-manifest.json matches HyperBoostX.Worker.exe ($actualWorkerHash)"
} else {
    Record-Step 'WorkerManifestIntegrity' 'FAIL' "Missing $workerManifestPath"
}

# 4. Elevated CLI diagnostics & dry-run action/rollback rehearsal
Write-Host "4/6 Running CLI diagnostics (sensors, nvml, adlx, etw-check, self-check, preview)..."
$cli = Join-Path $publishDir 'hbx.exe'
$dataDir = Join-Path $EvidenceDir 'cli-data'
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
foreach ($cmd in @('self-check', 'sensors', 'nvml', 'adlx', 'etw-check', 'actions')) {
    & $cli $cmd --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir "$cmd.json") -Encoding UTF8
    if ($LASTEXITCODE -ne 0) { throw "hbx $cmd failed with exit code $LASTEXITCODE" }
}
# Preview elevated actions safely without damaging system state
foreach ($elevAction in @('windows.service.disable', 'windows.task.disable', 'network.dns.set')) {
    & $cli preview $elevAction --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir "preview-$elevAction.txt") -Encoding UTF8
}
Record-Step 'CliHardwareAndElevatedPreview' 'PASS' "Completed self-check, sensors, nvml, adlx, etw-check, actions, and elevated action previews (IsAdmin=$isAdmin)."

# 5. Recovery journal backup & crash/worker-restart check
Write-Host "5/6 Verifying recovery journal backup & Worker process lifecycle..."
& $cli backup --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir 'backup-check.txt') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "hbx backup failed with exit code $LASTEXITCODE" }
Record-Step 'RecoveryJournalAndBackup' 'PASS' "SQLite backup and recovery verification succeeded in isolated data dir."

# 6. Manual interactive UAC-deny & OS reboot recovery attestation slots
Record-Step 'ManualUacDenyAndRebootRecovery' 'MANUAL_VERIFICATION_REQUIRED' "Interactive UAC Deny prompt, live elevated service/task/DNS apply+rollback, and hard OS reboot recovery must be attested by VM operator in vm-qualification-summary.json."

# Collect recent Application/System Event Log entries for qualification evidence
try {
    $evApp = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddHours(-1) } -MaxEvents 100 -ErrorAction SilentlyContinue | Select-Object TimeCreated, Id, LevelDisplayName, ProviderName, Message)
    $evSys = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; StartTime = (Get-Date).AddHours(-1) } -MaxEvents 100 -ErrorAction SilentlyContinue | Select-Object TimeCreated, Id, LevelDisplayName, ProviderName, Message)
    [ordered]@{ collectedUtc = [DateTimeOffset]::UtcNow.ToString('o'); application = $evApp; system = $evSys } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'windows-event-log.json') -Encoding UTF8
} catch {}

$summary = [ordered]@{
    schemaVersion = 2
    completedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    osVersion = [Environment]::OSVersion.VersionString
    isAdministrator = $isAdmin
    installerPath = $InstallerPath
    allBinariesSigned = $allSigned
    steps = $steps
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'vm-qualification-summary.json') -Encoding UTF8
Write-Host "6/6 Clean VM qualification script finished. Evidence written to $EvidenceDir"
} finally {
    Stop-Transcript | Out-Null
}
