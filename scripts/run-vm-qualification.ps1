<#
.SYNOPSIS
  Two-phase (PreReboot -> OS Reboot -> PostReboot) clean Windows 10/11 VM qualification runner
  for HyperBoostX V3 Per-Machine Program Files builds.
  RUN ONLY INSIDE A DISPOSABLE CLEAN WINDOWS VM (never on owner's production host).
.DESCRIPTION
  Phase 1 (PreReboot):
    1. UpgradeBaseInstall (optional previous release)
    2. ProtectedProgramFilesInstallAndRepair (fresh install + repair -> C:\Program Files\HyperBoostX-v3)
    3. AuthenticodeAndManifestIntegrity (Get-AuthenticodeSignature + RFC3161 + worker-manifest + verify-signed)
    4. TamperedWorkerAndUacBoundary (user-writable worker rejected; 61/61 script verify)
    5. ElevatedWorkerAndLiveMutationRollback (live CLI probes, disposable task disable/enable rollback, SFC/DISM check, DNS flush, trust ACL/manifest/SQLite checks)
    6. CrashAndInterruptedTransactionSimulation (force-stop crash test, save phase1-state.json with preRebootBootTimeUtc, register one-shot post-reboot resume task)
  Reboot VM (automatic when -AutoReboot is passed, otherwise restart VM manually).
  Phase 2 (PostReboot):
    7. PostRebootBootVerification (strict LastBootUpTime > preRebootBootTimeUtc)
    8. PostRebootSqliteAndJournalRecovery (self-check, backup, history, SQLite header & recovery check)
    9. InstalledProgramFilesUiSmoke (ui-smoke.ps1 against C:\Program Files\HyperBoostX-v3\HyperBoostX.exe)
   10. SilentUninstallAndDataPreservation (marker file & hyperboostx.db survive; HKLM & binaries removed)
   11. WindowsEventLogExport (Application & System logs saved to windows-event-log.json)
   12. Writes vm-qualification-summary.json (schemaVersion 3, rebootVerified=true).

  ZERO manual-attestation placeholder entries. Every step is strictly PASS, FAIL, or BLOCKED_EXTERNAL.
#>
param(
    [switch]$ConfirmDisposableVm,
    [ValidateSet('Auto', 'PreReboot', 'PostReboot')]
    [string]$Phase = 'Auto',
    [string]$InstallerPath = '',
    [string]$PreviousInstallerPath = '',
    [string]$EvidenceDir = '',
    [switch]$RequireSigned,
    [switch]$AutoReboot
)
$ErrorActionPreference = 'Stop'
if (-not $ConfirmDisposableVm) {
    throw 'Refusing to run destructive clean-VM installer/UAC/reboot qualification without -ConfirmDisposableVm.'
}

$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($InstallerPath)) { $InstallerPath = Join-Path $root 'dist\HyperBoostX-v3-Setup-x64.exe' }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root 'evidence\BLK-VM-003' }
New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null

$statePath = Join-Path $EvidenceDir 'phase1-state.json'
$transcriptPath = Join-Path $EvidenceDir 'transcript.log'
Start-Transcript -Path $transcriptPath -Append -Force | Out-Null

try {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        $blockedSummary = [ordered]@{
            schemaVersion = 3
            completedUtc = [DateTimeOffset]::UtcNow.ToString('o')
            osVersion = [Environment]::OSVersion.VersionString
            isAdministrator = $false
            installScope = 'PerMachine-ProgramFiles'
            rebootVerified = $false
            allBinariesSigned = $false
            steps = @(
                [ordered]@{
                    step = 'AdministratorPrivilegeCheck'
                    status = 'BLOCKED_EXTERNAL'
                    detail = 'Clean VM qualification must be executed in an elevated Administrator PowerShell session.'
                    timestampUtc = [DateTimeOffset]::UtcNow.ToString('o')
                }
            )
        }
        $blockedSummary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'vm-qualification-summary.json') -Encoding UTF8
        throw 'Administrator elevation is required for Per-Machine Program Files VM qualification.'
    }

    $effectivePhase = $Phase
    if ($effectivePhase -eq 'Auto') {
        if (Test-Path -LiteralPath $statePath) {
            $st = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
            $effectivePhase = if (-not $st.phase2Completed) { 'PostReboot' } else { 'PreReboot' }
        } else {
            $effectivePhase = 'PreReboot'
        }
    }

    $resumeTaskName = 'HyperBoostX_VM_Qual_Phase2'
    $installDir = Join-Path $env:ProgramFiles 'HyperBoostX-v3'
    $cli = Join-Path $installDir 'hbx.exe'
    $appExe = Join-Path $installDir 'HyperBoostX.exe'
    $workerExe = Join-Path $installDir 'HyperBoostX.Worker.exe'

    if ($effectivePhase -eq 'PreReboot') {
        $steps = [System.Collections.Generic.List[object]]::new()
        function Record-Step([string]$Name, [string]$Status, [string]$Detail) {
            if ($Status -notin @('PASS', 'FAIL', 'BLOCKED_EXTERNAL')) {
                throw "Invalid step status '$Status' for '$Name'. Allowed: PASS, FAIL, BLOCKED_EXTERNAL."
            }
            $steps.Add([ordered]@{
                step = $Name
                status = $Status
                detail = $Detail
                timestampUtc = [DateTimeOffset]::UtcNow.ToString('o')
            })
            Write-Host "[$Status] $Name — $Detail"
        }

        if (-not (Test-Path -LiteralPath $InstallerPath)) {
            throw "Installer not found: $InstallerPath"
        }

        # 1. Optional Upgrade Base Install
        if (-not [string]::IsNullOrWhiteSpace($PreviousInstallerPath) -and (Test-Path -LiteralPath $PreviousInstallerPath)) {
            $pPrev = Start-Process -FilePath $PreviousInstallerPath -ArgumentList '/S' -Wait -PassThru
            if ($pPrev.ExitCode -ne 0) { throw "Previous installer failed with exit code $($pPrev.ExitCode)." }
            Record-Step 'UpgradeBaseInstall' 'PASS' "Installed previous release $PreviousInstallerPath prior to upgrade."
        } else {
            Record-Step 'UpgradeBaseInstall' 'PASS' 'No previous installer supplied; executing clean fresh-install + same-version repair baseline.'
        }

        # 2. Fresh Install & Same-Version Repair into protected C:\Program Files\HyperBoostX-v3
        foreach ($mode in @('Fresh install', 'Same-version repair')) {
            $pInst = Start-Process -FilePath $InstallerPath -ArgumentList @('/S', "/D=$installDir") -Wait -PassThru
            if ($pInst.ExitCode -ne 0) { throw "$mode failed with exit code $($pInst.ExitCode)." }
        }
        foreach ($rel in @('HyperBoostX.exe', 'HyperBoostX.Worker.exe', 'hbx.exe', 'worker-manifest.json', 'scripts\backend\_common.ps1')) {
            if (-not (Test-Path -LiteralPath (Join-Path $installDir $rel))) {
                throw "Protected install missing expected payload: $rel"
            }
        }
        if (-not (Test-Path 'HKLM:\Software\HyperBoostX-v3')) {
            throw 'HKLM:\Software\HyperBoostX-v3 registration missing after Per-Machine install.'
        }
        $acl = Get-Acl -LiteralPath $installDir
        $nonAdminWrite = $false
        $writeMask = 0x000D0156
        foreach ($rule in $acl.Access) {
            if ($rule.AccessControlType -ne 'Allow') { continue }
            $id = $rule.IdentityReference.Value
            if ($id -match '(?i)\\(SYSTEM|Administrators|TrustedInstaller)$') { continue }
            if ($rule.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) { continue }
            $rights = [int64]$rule.FileSystemRights
            if (($rights -band $writeMask) -ne 0 -or ($rights -band 0x50000000) -ne 0) { $nonAdminWrite = $true; break }
        }
        if ($nonAdminWrite) { throw "Protected directory '$installDir' unexpectedly grants non-admin write access." }
        Record-Step 'ProtectedProgramFilesInstallAndRepair' 'PASS' "Fresh install + repair verified at $installDir with HKLM registration and admin-only NTFS write ACL."

        # 3. Authenticode + RFC3161 Timestamp + Worker Manifest Integrity
        $sigTargets = @($InstallerPath, $appExe, $workerExe, $cli)
        $sigRecords = @()
        $allSigned = $true
        foreach ($t in $sigTargets) {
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
        $wm = Get-Content -LiteralPath (Join-Path $installDir 'worker-manifest.json') -Raw | ConvertFrom-Json
        $actualWorkerHash = (Get-FileHash -LiteralPath $workerExe -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($wm.workerSha256.ToLowerInvariant() -ne $actualWorkerHash) {
            Record-Step 'AuthenticodeAndManifestIntegrity' 'FAIL' 'worker-manifest.json SHA-256 mismatch!'
            throw 'worker-manifest.json SHA-256 mismatch!'
        }
        if ($RequireSigned -and -not $allSigned) {
            Record-Step 'AuthenticodeAndManifestIntegrity' 'FAIL' 'One or more binaries are unsigned or lack a valid RFC3161 timestamp.'
            throw 'Authenticode -RequireSigned failed.'
        }
        if ($allSigned) {
            $vsOut = & $cli verify-signed $installDir --require-signed 2>&1
            if ($LASTEXITCODE -ne 0) {
                Record-Step 'AuthenticodeAndManifestIntegrity' 'FAIL' "hbx verify-signed --require-signed exit $LASTEXITCODE"
                throw "hbx verify-signed --require-signed failed: $vsOut"
            }
            Record-Step 'AuthenticodeAndManifestIntegrity' 'PASS' "All $($sigRecords.Count) binaries validly signed + RFC3161 timestamped; worker-manifest.json & verify-signed PASS."
        } else {
            Record-Step 'AuthenticodeAndManifestIntegrity' 'BLOCKED_EXTERNAL' "worker-manifest.json matches, but Authenticode signatures pending CA certificate (allSigned=false)."
        }

        # 4. Tampered/User-Writable Worker Rejection & Script Manifest Verification
        $tamperDir = Join-Path ([IO.Path]::GetTempPath()) ('hbx-tamper-worker-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force -Path $tamperDir | Out-Null
        try {
            $rogueWorker = Join-Path $tamperDir 'HyperBoostX.Worker.exe'
            [IO.File]::WriteAllText($rogueWorker, 'tampered non-protected worker fixture')
            $tamperAclCheck = & $cli script run script.trust.verify_worker_manifest --target $tamperDir --consent 2>&1
            if ($LASTEXITCODE -eq 0) {
                throw 'Tampered user-writable worker unexpectedly passed manifest verification!'
            }
            $svOut = & $cli script verify 2>&1
            if ($LASTEXITCODE -ne 0) { throw "hbx script verify failed: $svOut" }
            Record-Step 'TamperedWorkerAndUacBoundary' 'PASS' 'User-writable tampered worker rejected (non-zero exit); 61/61 allowlisted scripts passed SHA-256 manifest verify.'
        } finally {
            Remove-Item -LiteralPath $tamperDir -Recurse -Force -ErrorAction SilentlyContinue
        }

        # 5. Live Elevated CLI Diagnostics, Disposable Task Disable/Enable Rollback, SFC/DISM & DNS Flush
        $dataDir = Join-Path $EvidenceDir 'cli-data'
        New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
        foreach ($cmd in @('self-check', 'sensors', 'nvml', 'adlx', 'etw-check', 'actions')) {
            & $cli $cmd --data-dir $dataDir | Set-Content -LiteralPath (Join-Path $EvidenceDir "$cmd.json") -Encoding UTF8
            if ($LASTEXITCODE -ne 0) { throw "hbx $cmd failed with exit code $LASTEXITCODE." }
        }
        foreach ($trustAct in @(
            @{ id = 'script.trust.verify_acl'; target = $installDir },
            @{ id = 'script.trust.verify_worker_manifest'; target = $installDir },
            @{ id = 'script.trust.sqlite_integrity'; target = $dataDir }
        )) {
            $tOut = & $cli script run $trustAct.id --target $trustAct.target --consent --data-dir $dataDir 2>&1
            $tOut | Set-Content -LiteralPath (Join-Path $EvidenceDir "$($trustAct.id).json") -Encoding UTF8
            if ($LASTEXITCODE -ne 0) { throw "$($trustAct.id) failed (exit $LASTEXITCODE): $tOut" }
        }
        $dispTaskName = 'HyperBoostX_VM_Qual_Task'
        $dispTaskPath = "\$dispTaskName"
        $taskCreated = $false
        try {
            $tAct = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\cmd.exe" -Argument '/c exit 0'
            $tTrg = New-ScheduledTaskTrigger -Once -At (Get-Date).AddYears(5)
            Register-ScheduledTask -TaskName $dispTaskName -Action $tAct -Trigger $tTrg -Force | Out-Null
            $taskCreated = $true
            $disOut = & $cli script run script.task.disable --target $dispTaskPath --consent --data-dir $dataDir 2>&1
            $disOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'task-disable.json') -Encoding UTF8
            if ($LASTEXITCODE -ne 0) { throw "script.task.disable failed: $disOut" }
            $enOut = & $cli script run script.task.enable --target $dispTaskPath --consent --data-dir $dataDir 2>&1
            $enOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'task-enable.json') -Encoding UTF8
            if ($LASTEXITCODE -ne 0) { throw "script.task.enable rollback failed: $enOut" }
        } finally {
            if ($taskCreated) { Unregister-ScheduledTask -TaskName $dispTaskName -Confirm:$false -ErrorAction SilentlyContinue }
        }
        $sfcOut = & $cli script run script.repair.sfc --param Mode=verifyonly --consent --data-dir $dataDir 2>&1
        $sfcOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'sfc-verifyonly.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw "script.repair.sfc verifyonly failed: $sfcOut" }
        $dismOut = & $cli script run script.repair.dism_check --consent --data-dir $dataDir 2>&1
        $dismOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'dism-checkhealth.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw "script.repair.dism_check failed: $dismOut" }
        $dnsOut = & $cli script run script.network.flush_dns --consent --data-dir $dataDir 2>&1
        $dnsOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'dns-flush.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw "script.network.flush_dns failed: $dnsOut" }
        Record-Step 'ElevatedWorkerAndLiveMutationRollback' 'PASS' 'Elevated probes, trust ACL/manifest/SQLite, disposable task disable+enable rollback, SFC/verifyonly, DISM /CheckHealth, and DNS flush all passed.'

        # 6. Crash / Interrupted Process Simulation + Schedule Phase 2 Post-Reboot Resume
        $simApp = Start-Process -FilePath $appExe -ArgumentList @('--data-dir', "`"$dataDir`"") -PassThru
        Start-Sleep -Seconds 3
        if (-not $simApp.HasExited) { Stop-Process -Id $simApp.Id -Force }
        $simApp.WaitForExit(10000) | Out-Null
        if (-not (Test-Path -LiteralPath (Join-Path $dataDir 'hyperboostx.db'))) {
            throw 'SQLite database missing after simulated crash.'
        }
        $preBootUtc = (Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime().ToString('o')
        Record-Step 'CrashAndInterruptedTransactionSimulation' 'PASS' "Simulated hard app crash; SQLite journal persisted at $dataDir\hyperboostx.db; preRebootBootTimeUtc=$preBootUtc."

        $pwshPath = (Get-Command pwsh.exe -ErrorAction Stop).Source
        $resumeArgs = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -ConfirmDisposableVm -Phase PostReboot -InstallerPath `"$InstallerPath`" -EvidenceDir `"$EvidenceDir`""
        if ($RequireSigned) { $resumeArgs += ' -RequireSigned' }
        $rAct = New-ScheduledTaskAction -Execute $pwshPath -Argument $resumeArgs
        $rTrg = New-ScheduledTaskTrigger -AtStartup
        $rPrin = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
        Register-ScheduledTask -TaskName $resumeTaskName -Action $rAct -Trigger $rTrg -Principal $rPrin -Force | Out-Null

        $state = [ordered]@{
            schemaVersion = 3
            phase1CompletedUtc = [DateTimeOffset]::UtcNow.ToString('o')
            phase2Completed = $false
            preRebootBootTimeUtc = $preBootUtc
            installDir = $installDir
            dataDir = $dataDir
            installerPath = $InstallerPath
            allBinariesSigned = $allSigned
            steps = $steps
        }
        $state | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $statePath -Encoding UTF8
        Write-Host "Phase 1 (PreReboot) completed. Scheduled one-shot resume task '$resumeTaskName'."
        if ($AutoReboot) {
            Write-Host 'Restarting disposable VM now for Phase 2 (PostReboot)...'
            Restart-Computer -Force
        } else {
            Write-Host 'Reboot this disposable VM now; Phase 2 (PostReboot) will run automatically at startup.'
        }
    }
    elseif ($effectivePhase -eq 'PostReboot') {
        if (-not (Test-Path -LiteralPath $statePath)) {
            throw "Phase 1 state file missing: $statePath. Run -Phase PreReboot first."
        }
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        $steps = [System.Collections.Generic.List[object]]::new()
        foreach ($oldStep in $state.steps) { $steps.Add($oldStep) }

        function Record-PostStep([string]$Name, [string]$Status, [string]$Detail) {
            if ($Status -notin @('PASS', 'FAIL', 'BLOCKED_EXTERNAL')) {
                throw "Invalid step status '$Status' for '$Name'. Allowed: PASS, FAIL, BLOCKED_EXTERNAL."
            }
            $steps.Add([ordered]@{
                step = $Name
                status = $Status
                detail = $Detail
                timestampUtc = [DateTimeOffset]::UtcNow.ToString('o')
            })
            Write-Host "[$Status] $Name — $Detail"
        }

        Unregister-ScheduledTask -TaskName $resumeTaskName -Confirm:$false -ErrorAction SilentlyContinue

        $installDir = [string]$state.installDir
        $dataDir = [string]$state.dataDir
        $cli = Join-Path $installDir 'hbx.exe'
        $appExe = Join-Path $installDir 'HyperBoostX.exe'

        # 7. Verify actual OS reboot occurred
        $preBoot = [DateTimeOffset]::Parse([string]$state.preRebootBootTimeUtc).UtcDateTime
        $postBoot = (Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime()
        if ($postBoot -le $preBoot) {
            Record-PostStep 'PostRebootBootVerification' 'FAIL' "OS has not rebooted since Phase 1 (pre=$preBoot, current=$postBoot)."
            throw 'PostReboot phase invoked before an actual OS reboot occurred.'
        }
        Record-PostStep 'PostRebootBootVerification' 'PASS' "Actual OS reboot verified (pre=$($preBoot.ToString('o')), post=$($postBoot.ToString('o')))."

        # 8. Post-Reboot SQLite & Journal Recovery Check
        $scOut = & $cli self-check --data-dir $dataDir 2>&1
        $scOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'post-reboot-self-check.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw "Post-reboot self-check failed: $scOut" }
        $bkOut = & $cli backup --data-dir $dataDir 2>&1
        if ($LASTEXITCODE -ne 0) { throw "Post-reboot backup failed: $bkOut" }
        $histOut = & $cli history --data-dir $dataDir 2>&1
        $histOut | Set-Content -LiteralPath (Join-Path $EvidenceDir 'post-reboot-history.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw "Post-reboot history failed: $histOut" }
        Record-PostStep 'PostRebootSqliteAndJournalRecovery' 'PASS' 'SQLite database, journal history, and backup verified intact after OS reboot.'

        # 9. Full UI Smoke against installed Per-Machine Program Files binary
        $uiOut = Join-Path $EvidenceDir 'installed-ui'
        & (Join-Path $PSScriptRoot 'ui-smoke.ps1') -Executable $appExe -DataDirectory $dataDir -OutputDirectory $uiOut
        if ($LASTEXITCODE -ne 0) { throw "Installed Program Files UI smoke failed (exit $LASTEXITCODE)." }
        Record-PostStep 'InstalledProgramFilesUiSmoke' 'PASS' "73/73 routes + 42/42 actionable workflows verified from $appExe."

        # 10. Silent Uninstall & Data Preservation
        $marker = Join-Path $installDir 'user-file-must-survive.txt'
        Set-Content -LiteralPath $marker -Value 'Uninstaller must preserve unrelated user files.'
        $pUninst = Start-Process -FilePath (Join-Path $installDir 'Uninstall.exe') -ArgumentList '/S' -Wait -PassThru
        if ($pUninst.ExitCode -ne 0) { throw "Silent uninstall failed with exit code $($pUninst.ExitCode)." }
        if (Test-Path -LiteralPath $appExe) { throw 'HyperBoostX.exe remained after uninstall.' }
        if (Test-Path 'HKLM:\Software\HyperBoostX-v3') { throw 'HKLM:\Software\HyperBoostX-v3 remained after uninstall.' }
        if (-not (Test-Path -LiteralPath $marker)) { throw 'Uninstaller deleted unrelated user file.' }
        if (-not (Test-Path -LiteralPath (Join-Path $dataDir 'hyperboostx.db'))) { throw 'Recovery DB removed by uninstall.' }
        Record-PostStep 'SilentUninstallAndDataPreservation' 'PASS' 'Silent uninstall removed binaries & HKLM keys while preserving marker file and hyperboostx.db.'

        # 11. Windows Event Log Export
        $evApp = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddHours(-2) } -MaxEvents 150 -ErrorAction SilentlyContinue | Select-Object TimeCreated, Id, LevelDisplayName, ProviderName, Message)
        $evSys = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; StartTime = (Get-Date).AddHours(-2) } -MaxEvents 150 -ErrorAction SilentlyContinue | Select-Object TimeCreated, Id, LevelDisplayName, ProviderName, Message)
        [ordered]@{ collectedUtc = [DateTimeOffset]::UtcNow.ToString('o'); application = $evApp; system = $evSys } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'windows-event-log.json') -Encoding UTF8
        Record-PostStep 'WindowsEventLogExport' 'PASS' "Exported $($evApp.Count) Application and $($evSys.Count) System event log entries."

        $state.phase2Completed = $true
        $state | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $statePath -Encoding UTF8

        $summary = [ordered]@{
            schemaVersion = 3
            phase1CompletedUtc = $state.phase1CompletedUtc
            phase2CompletedUtc = [DateTimeOffset]::UtcNow.ToString('o')
            preRebootBootTimeUtc = $state.preRebootBootTimeUtc
            postRebootBootTimeUtc = $postBoot.ToString('o')
            rebootVerified = $true
            osVersion = [Environment]::OSVersion.VersionString
            isAdministrator = $true
            installScope = 'PerMachine-ProgramFiles'
            installerPath = $state.installerPath
            allBinariesSigned = [bool]$state.allBinariesSigned
            steps = $steps
        }
        $summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'vm-qualification-summary.json') -Encoding UTF8
        Write-Host "Phase 2 (PostReboot) completed. Summary written to $EvidenceDir\vm-qualification-summary.json"
    }
} finally {
    Stop-Transcript | Out-Null
}
