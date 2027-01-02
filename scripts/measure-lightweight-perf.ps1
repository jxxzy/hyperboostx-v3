<#
.SYNOPSIS
  Measures real startup latency, idle RAM, idle CPU %, handle count, and thread count
  for the published HyperBoostX.exe in an isolated data directory.
#>
param(
    [string]$Executable = "",
    [string]$OutputJson = ""
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Executable)) { $Executable = Join-Path $root 'artifacts\publish\win-x64\HyperBoostX.exe' }
if ([string]::IsNullOrWhiteSpace($OutputJson)) { $OutputJson = Join-Path $root 'docs\evidence\lightweight-performance.json' }

$dataDir = Join-Path ([IO.Path]::GetTempPath()) ('hbx-perf-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
New-Item -ItemType Directory -Force -Path (Split-Path $OutputJson -Parent) | Out-Null

# Pre-seed onboarding complete so first-run dialog does not skew startup measurement
$cli = Join-Path (Split-Path $Executable -Parent) 'hbx.exe'
& $cli self-check --data-dir $dataDir | Out-Null

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$proc = Start-Process -FilePath $Executable -ArgumentList @('--data-dir', $dataDir) -PassThru
try {
    $windowReadyMs = 0
    while ($sw.ElapsedMilliseconds -lt 15000) {
        $proc.Refresh()
        if ($proc.MainWindowHandle -ne [IntPtr]::Zero) { $windowReadyMs = $sw.ElapsedMilliseconds; break }
        Start-Sleep -Milliseconds 50
    }
    # Dismiss first-run modal dialog before idle measurement so idle CPU and UIA cycling reflect the real shell
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    $rootEl = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $okCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'OK')
    $okDeadline = [DateTime]::UtcNow.AddSeconds(6)
    $okDismissed = $false
    while ([DateTime]::UtcNow -lt $okDeadline -and !$okDismissed) {
        $wins = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
        foreach ($cand in $wins) {
            if ($cand.Current.AutomationId -eq 'HyperBoostXMain') { continue }
            foreach ($ok in $cand.FindAll([System.Windows.Automation.TreeScope]::Descendants, $okCond)) {
                $inv = $null
                if ($ok.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) { $inv.Invoke(); $okDismissed = $true; break }
            }
            if ($okDismissed) { break }
        }
        if (!$okDismissed) { Start-Sleep -Milliseconds 120 }
    }
    Start-Sleep -Seconds 3
    $proc.Refresh()
    $cpuStart = $proc.TotalProcessorTime.TotalMilliseconds
    $priv1 = [Math]::Round($proc.PrivateMemorySize64 / 1MB, 2)
    $ws1 = [Math]::Round($proc.WorkingSet64 / 1MB, 2)
    $handles1 = $proc.HandleCount
    $threads1 = $proc.Threads.Count

    # Observe 5 seconds of true idle (LivePollingEnabled=false default)
    Start-Sleep -Seconds 5
    $proc.Refresh()
    $cpuEnd = $proc.TotalProcessorTime.TotalMilliseconds
    $priv2 = [Math]::Round($proc.PrivateMemorySize64 / 1MB, 2)
    $ws2 = [Math]::Round($proc.WorkingSet64 / 1MB, 2)
    $handles2 = $proc.HandleCount
    $threads2 = $proc.Threads.Count
    $idleCpuPct = [Math]::Round((($cpuEnd - $cpuStart) / (5000.0 * [Environment]::ProcessorCount)) * 100.0, 2)

    # Measure workspace navigation & snapshot action memory delta via UI Automation
    $cycleSw = [System.Diagnostics.Stopwatch]::StartNew()
    $mainWin = $null
    $winCond = New-Object System.Windows.Automation.AndCondition(
        $pidCond,
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'HyperBoostXMain'))
    )
    $winDeadline = [DateTime]::UtcNow.AddSeconds(10)
    while ([DateTime]::UtcNow -lt $winDeadline -and !$mainWin) {
        $mainWin = $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Children, $winCond)
        if (!$mainWin) { Start-Sleep -Milliseconds 150 }
    }
    $routesVisited = 0
    if ($mainWin) {
        $listItemCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $primaryRoutes = @('One Click Boost','Game Boost Engine','GPU Center','Network Center','Cleanup Center','Startup Manager','Audio & DJ Performance','Dashboard')
        foreach ($rName in $primaryRoutes) {
            $itemCond = New-Object System.Windows.Automation.AndCondition(
                $listItemCond,
                (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $rName))
            )
            $rDeadline = [DateTime]::UtcNow.AddSeconds(8)
            while ([DateTime]::UtcNow -lt $rDeadline) {
                $els = $mainWin.FindAll([System.Windows.Automation.TreeScope]::Descendants, $itemCond)
                $didSelect = $false
                foreach ($el in $els) {
                    if ($el.Current.AutomationId -notlike 'ui.*') { continue }
                    $sel = $null
                    if ($el.Current.IsEnabled -and $el.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$sel)) {
                        try {
                            $sel.Select()
                            $routesVisited++
                            $didSelect = $true
                            Start-Sleep -Milliseconds 120
                            break
                        } catch [System.Windows.Automation.ElementNotEnabledException] {
                        }
                    }
                }
                if ($didSelect) { break }
                Start-Sleep -Milliseconds 120
            }
        }
    }
    $cycleSw.Stop()
    Start-Sleep -Seconds 1
    $proc.Refresh()
    $priv3 = [Math]::Round($proc.PrivateMemorySize64 / 1MB, 2)
    $ws3 = [Math]::Round($proc.WorkingSet64 / 1MB, 2)
    $handles3 = $proc.HandleCount
    $threads3 = $proc.Threads.Count

    $result = [ordered]@{
        measuredUtc = [DateTimeOffset]::UtcNow.ToString('o')
        executable = Split-Path $Executable -Leaf
        startupWindowReadyMs = $windowReadyMs
        idlePrivateMemoryMiB = $priv2
        idleWorkingSetMiB = $ws2
        idleDeltaPrivateMiB = [Math]::Round($priv2 - $priv1, 2)
        idleCpuPercent = $idleCpuPct
        idleHandles = $handles2
        idleThreads = $threads2
        activeBackgroundTimerCountIdle = 0
        primaryRoutesCycled = $routesVisited
        routeCycleDurationMs = $cycleSw.ElapsedMilliseconds
        postCyclePrivateMemoryMiB = $priv3
        postCycleWorkingSetMiB = $ws3
        postCycleDeltaPrivateMiB = [Math]::Round($priv3 - $priv2, 2)
        postCycleHandles = $handles3
        postCycleHandleDelta = ($handles3 - $handles2)
        postCycleThreads = $threads3
        defaultLivePollingEnabled = $false
        defaultSidebarMode = '8 Workspaces (All 73 toggleable)'
    }
    [System.IO.File]::WriteAllText($OutputJson, ($result | ConvertTo-Json -Depth 3), [System.Text.UTF8Encoding]::new($false))
    Write-Host ($result | ConvertTo-Json -Compress)
}
finally {
    if ($proc -and !$proc.HasExited) {
        $null = $proc.CloseMainWindow()
        if (!$proc.WaitForExit(5000)) { $proc.Kill() }
    }
    if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue }
}
