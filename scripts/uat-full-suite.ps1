<#
.SYNOPSIS
  HyperBoostX V3 Full Automated UAT Suite:
    1. 73/73 UI route & workflow smoke (scripts/ui-smoke.ps1)
    2. 3-language live switching check via UIAutomation (id-ID -> en-US -> ja-JP -> id-ID)
    3. hbx.exe CLI UAT across core & newly added standalone verbs
    4. Lightweight performance benchmark (scripts/measure-lightweight-perf.ps1)
    5. Static dead-menu / stub / bare-button audit
  Writes:
    - docs/evidence/uat-full-report.json
    - docs/UAT_AUTOMATION_REPORT.md
    - docs/DEAD_MENU_AND_STUB_AUDIT.md
#>
param(
    [string]$Executable = "",
    [string]$OutputDirectory = ""
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Executable)) { $Executable = Join-Path $root 'artifacts\publish\win-x64\HyperBoostX.exe' }
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('hbx-uat-' + [Guid]::NewGuid().ToString('N')) }
$dataDir = Join-Path $OutputDirectory 'data'
$smokeOut = Join-Path $OutputDirectory 'ui-smoke'
New-Item -ItemType Directory -Force -Path $OutputDirectory, $dataDir, $smokeOut | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $root 'docs\evidence') | Out-Null

$cli = Join-Path (Split-Path -Parent $Executable) 'hbx.exe'
if (!(Test-Path -LiteralPath $Executable) -or !(Test-Path -LiteralPath $cli)) {
    throw "Published HyperBoostX.exe / hbx.exe not found next to '$Executable'. Run scripts/package.ps1 first."
}

$startedUtc = [DateTimeOffset]::UtcNow.ToString('o')
Write-Host "=== [1/5] Running 73/73 UI Smoke & Workflow Suite ==="
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'ui-smoke.ps1') -Executable $Executable -DataDirectory $dataDir -OutputDirectory $smokeOut
if ($LASTEXITCODE -ne 0) { throw "ui-smoke.ps1 failed with exit code $LASTEXITCODE" }
$uiCov = Get-Content -LiteralPath (Join-Path $root 'docs\registry\ui-action-coverage.json') -Raw | ConvertFrom-Json

Write-Host "=== [2/5] Running 3-Language Live UI Switching Check ==="
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$langData = Join-Path $OutputDirectory 'lang-data'
New-Item -ItemType Directory -Force -Path $langData | Out-Null
& $cli self-check --data-dir $langData | Out-Null
$langProc = Start-Process -FilePath $Executable -ArgumentList @('--data-dir', ('"' + $langData + '"')) -PassThru
$langResults = @()
try {
    $rootEl = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $langProc.Id)
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    $win = $null
    while ([DateTime]::UtcNow -lt $deadline) {
        $win = $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Children, $pidCond)
        if ($win) { break }
        Start-Sleep -Milliseconds 250
    }
    $okCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'OK')
    $okDeadline = [DateTime]::UtcNow.AddSeconds(5)
    $dismissed = $false
    while ([DateTime]::UtcNow -lt $okDeadline -and !$dismissed) {
        $wins = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
        foreach ($cand in $wins) {
            foreach ($ok in $cand.FindAll([System.Windows.Automation.TreeScope]::Descendants, $okCond)) {
                $inv = $null
                if ($ok.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) {
                    $inv.Invoke()
                    $dismissed = $true
                    break
                }
            }
            if ($dismissed) { break }
        }
        if (!$dismissed) { Start-Sleep -Milliseconds 150 }
    }
    Start-Sleep -Seconds 2
    $wins = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
    foreach ($cand in $wins) { if ($cand.Current.AutomationId -eq 'HyperBoostXMain') { $win = $cand } }

    $comboCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'LanguageSelection')
    $combo = $null
    $comboDeadline = [DateTime]::UtcNow.AddSeconds(15)
    while ([DateTime]::UtcNow -lt $comboDeadline) {
        $combo = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $comboCond)
        if ($combo -and $combo.Current.IsEnabled) { break }
        Start-Sleep -Milliseconds 150
    }
    if (!$combo) { throw 'LanguageSelection combo not found for live language switch UAT.' }
    $listItemCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $jaLabel = [string]([char]0x65E5) + ([char]0x672C) + ([char]0x8A9E)
    foreach ($targetLabel in @('Bahasa Indonesia', 'English', $jaLabel, 'Bahasa Indonesia')) {
        $exp = $null
        if (!$combo.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$exp)) { throw 'Language combo not expandable.' }
        try { $combo.SetFocus() } catch {}
        $exp.Expand()
        $optCond = New-Object System.Windows.Automation.AndCondition(
            $listItemCond,
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $targetLabel))
        )
        $sel = $null
        $optDeadline = [DateTime]::UtcNow.AddSeconds(5)
        while ([DateTime]::UtcNow -lt $optDeadline) {
            Start-Sleep -Milliseconds 120
            $opts = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $optCond)
            foreach ($o in $opts) { if ($o.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$sel)) { break } }
            if ($sel) { break }
            $rootOpts = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.AndCondition($pidCond, $optCond)))
            foreach ($o in $rootOpts) { if ($o.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$sel)) { break } }
            if ($sel) { break }
            if ($exp.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $exp.Expand() }
        }
        if (!$sel) {
            $seen = @($win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $listItemCond) | ForEach-Object { $_.Current.Name }) -join ', '
            throw "Language option unavailable: $targetLabel (visible ListItems: $seen)"
        }
        $sel.Select()
        $exp.Collapse()
        Start-Sleep -Milliseconds 300
        $langResults += [pscustomobject]@{ language = $targetLabel; selected = $true }
    }
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    $null = $langProc.WaitForExit(10000)
}
finally {
    if ($langProc -and !$langProc.HasExited) { Stop-Process -Id $langProc.Id -Force -ErrorAction SilentlyContinue }
}

Write-Host "=== [3/5] Running hbx.exe CLI UAT ==="
$cliData = Join-Path $OutputDirectory 'cli-data'
New-Item -ItemType Directory -Force -Path $cliData | Out-Null
$cliChecks = @()
$cliVerbs = @(
    @('self-check'),
    @('actions'),
    @('cpu-turbo-pdh'),
    @('local-ai-probe'),
    @('updates-structured'),
    @('repair-diagnose'),
    @('advanced-tweaks'),
    @('capability-matrix'),
    @('broker-list'),
    @('script', 'verify')
)
foreach ($argsList in $cliVerbs) {
    $verbName = ($argsList -join ' ')
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $out = & $cli @argsList --data-dir $cliData 2>&1
    $code = $LASTEXITCODE
    $sw.Stop()
    $ok = ($code -eq 0) -and (($out | Out-String).Trim().Length -gt 2)
    $cliChecks += [pscustomobject]@{ command = $verbName; exitCode = $code; durationMs = $sw.ElapsedMilliseconds; passed = $ok }
    if (-not $ok) { throw "CLI UAT verb failed: hbx $verbName (exit=$code)" }
}

Write-Host "=== [4/5] Running Lightweight Performance Benchmark ==="
$perfOut = Join-Path $root 'docs\evidence\lightweight-performance.json'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'measure-lightweight-perf.ps1') -Executable $Executable -OutputJson $perfOut
if ($LASTEXITCODE -ne 0) { throw "measure-lightweight-perf.ps1 failed with exit code $LASTEXITCODE" }
$perf = Get-Content -LiteralPath $perfOut -Raw | ConvertFrom-Json

Write-Host "=== [5/5] Running Static Dead-Menu & Stub Audit ==="
$srcDir = Join-Path $root 'src'
$stubRegex = [regex]'\b(?:TODO|FIXME)\b|NotImplementedException|Coming Soon'
$bareBtnRegex = [regex]'<Button(?:\s|>)(?![^>]*(?:Command=|Click=))[^>]*>'
$stubHits = @()
$bareButtons = @()
foreach ($f in Get-ChildItem -LiteralPath $srcDir -Recurse -File -Include *.cs, *.xaml) {
    if ($f.FullName -match '\\(?:bin|obj)\\') { continue }
    $txt = [IO.File]::ReadAllText($f.FullName)
    if ($stubRegex.IsMatch($txt)) { $stubHits += $f.FullName.Substring($root.Length + 1) }
    if ($f.Extension -eq '.xaml' -and $bareBtnRegex.IsMatch($txt)) { $bareButtons += $f.FullName.Substring($root.Length + 1) }
}
$deadMenuCount = [int]$uiCov.deadMenuCount
if ($stubHits.Count -gt 0 -or $bareButtons.Count -gt 0 -or $deadMenuCount -ne 0) {
    throw "Static audit failed: stubs=$($stubHits.Count), bareButtons=$($bareButtons.Count), deadMenus=$deadMenuCount"
}

$report = [ordered]@{
    schemaVersion = 2
    generatedBy = 'scripts/uat-full-suite.ps1'
    startedUtc = $startedUtc
    completedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    executable = $Executable
    provenance = $uiCov.provenance
    uiSmoke = [ordered]@{
        routesSelected = $uiCov.routesSelected
        allRouteWorkflowsTotal = $uiCov.allRouteWorkflowsTotal
        allRouteWorkflowsPassed = $uiCov.allRouteWorkflowsPassed
        actionableRoutesTotal = $uiCov.actionableRoutesTotal
        actionableRoutesPassed = $uiCov.actionableRoutesPassed
        fullRollbackRoutesPassed = $uiCov.fullRollbackRoutesPassed
        elevationBoundaryRoutesPassed = $uiCov.elevationBoundaryRoutesPassed
        deadMenuCount = $deadMenuCount
    }
    languageSwitchChecks = $langResults
    cliUatTotal = $cliChecks.Count
    cliUatPassed = @($cliChecks | Where-Object { $_.passed }).Count
    cliChecks = $cliChecks
    performance = $perf
    staticAudit = [ordered]@{
        stubMarkerCount = $stubHits.Count
        bareButtonCount = $bareButtons.Count
        deadMenuCount = $deadMenuCount
    }
    allPassed = $true
}
$reportPath = Join-Path $root 'docs\evidence\uat-full-report.json'
[IO.File]::WriteAllText($reportPath, ($report | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))

$uatMd = @(
    '# HyperBoostX V3 — Automated Full UAT Report',
    '',
    "- **Completed UTC:** ``$($report.completedUtc)``",
    "- **Overall Result:** **``PASS``**",
    "- **UI Route & Workflow Smoke:** ``$($uiCov.allRouteWorkflowsPassed)/$($uiCov.allRouteWorkflowsTotal)`` route workflows passed (``$($uiCov.actionableRoutesPassed)/$($uiCov.actionableRoutesTotal)`` actionable with rollback/boundary, ``deadMenuCount = $deadMenuCount``)",
    "- **Live Language Switching:** ``$($langResults.Count)/$($langResults.Count)`` transitions (``id-ID -> en-US -> ja-JP -> id-ID``)",
    "- **CLI UAT (`hbx.exe`):** ``$($report.cliUatPassed)/$($report.cliUatTotal)`` verbs PASS",
    "- **Lightweight Performance:** startup=``$($perf.startupWindowReadyMs) ms``, idle RAM private=``$($perf.idlePrivateMemoryMiB) MiB``, idle CPU=``$($perf.idleCpuPercent)%``, idle timers=``$($perf.activeBackgroundTimerCountIdle)``",
    "- **Static Stub / Bare-Button Audit:** ``$($stubHits.Count)`` stubs, ``$($bareButtons.Count)`` bare buttons",
    '',
    '## CLI UAT Matrix',
    '',
    '| Command | Exit Code | Duration (ms) | Status |',
    '|---|---:|---:|---|'
)
foreach ($c in $cliChecks) {
    $uatMd += "| ``hbx $($c.command)`` | $($c.exitCode) | $($c.durationMs) | $(if($c.passed){'PASS'}else{'FAIL'}) |"
}
[IO.File]::WriteAllText((Join-Path $root 'docs\UAT_AUTOMATION_REPORT.md'), ($uatMd -join "`n") + "`n", [Text.UTF8Encoding]::new($false))

$auditMd = @(
    '# HyperBoostX V3 — Dead Menu, Stub & Bare-Button Audit',
    '',
    "- **Generated UTC:** ``$($report.completedUtc)``",
    "- **Routes Audited:** ``$($uiCov.routesSelected)/73``",
    "- **Dead Menus (`deadMenuCount`):** ``$deadMenuCount``",
    "- **Stub Markers (`TODO`/`FIXME`/`NotImplementedException`/`Coming Soon`):** ``$($stubHits.Count)``",
    "- **Bare `<Button>` Without `Command=` / `Click=`:** ``$($bareButtons.Count)``",
    "- **Result:** **``PASS``**",
    ''
)
[IO.File]::WriteAllText((Join-Path $root 'docs\DEAD_MENU_AND_STUB_AUDIT.md'), ($auditMd -join "`n") + "`n", [Text.UTF8Encoding]::new($false))

Write-Host "=== FULL UAT SUITE PASSED ==="
Write-Host "Report: $reportPath"
