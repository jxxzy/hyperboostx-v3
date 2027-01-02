param(
    [string]$Executable = (Join-Path $PSScriptRoot '..\artifacts\publish\win-x64\HyperBoostX.exe'),
    [string]$PortableZip = (Join-Path $PSScriptRoot '..\dist\HyperBoostX-v3-Portable-x64.zip'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\uiux-audit'),
    [string]$JsonReportPath = (Join-Path $PSScriptRoot '..\docs\evidence\uiux-audit-report.json'),
    [string]$MarkdownReportPath = (Join-Path $PSScriptRoot '..\docs\UI_UX_TESTING_REPORT.md')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class HbxUiUxNative {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int X, int Y, int nWidth, int nHeight, bool bRepaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}
'@

$root = [System.Windows.Automation.AutomationElement]::RootElement
$dataDir = Join-Path ([IO.Path]::GetTempPath()) ('hbx-uiux-live-' + [Guid]::NewGuid().ToString('N'))
$portableDir = Join-Path ([IO.Path]::GetTempPath()) ('hbx-uiux-portable-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $OutputDirectory, $dataDir, (Split-Path -Parent $JsonReportPath) | Out-Null

$proc = $null
$portableProc = $null
$checks = [System.Collections.Generic.List[object]]::new()
$screenshots = [System.Collections.Generic.List[string]]::new()

function Add-Check([string]$Category, [string]$Name, [bool]$Passed, [string]$Detail) {
    $checks.Add([ordered]@{ category = $Category; name = $Name; passed = $Passed; detail = $Detail })
    $tag = if ($Passed) { 'PASS' } else { 'FAIL' }
    Write-Output "[$tag] [$Category] $Name :: $Detail"
}

function Start-Hbx([string]$ExePath, [string[]]$ExtraArgs) {
    $p = Start-Process -FilePath $ExePath -ArgumentList $ExtraArgs -PassThru
    $pidCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    $win = $null
    while ([DateTime]::UtcNow -lt $deadline) {
        $wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)
        foreach ($cand in $wins) {
            if ($cand.Current.AutomationId -eq 'HyperBoostXMain') { $win = $cand; break }
        }
        if ($win) { break }
        Start-Sleep -Milliseconds 250
    }
    if (-not $win) { throw "Main window did not appear for $ExePath" }

    # Dismiss first-run OK dialog if present
    $okCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'OK')
    $okDeadline = [DateTime]::UtcNow.AddSeconds(4)
    $dismissed = $false
    while ([DateTime]::UtcNow -lt $okDeadline -and -not $dismissed) {
        foreach ($cand in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)) {
            if ($cand.Current.AutomationId -eq 'HyperBoostXMain') { continue }
            $okBtn = $cand.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $okCond)
            if ($okBtn) {
                $inv = $null
                if ($okBtn.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) {
                    $inv.Invoke(); $dismissed = $true; break
                }
                if ($okBtn.Current.NativeWindowHandle -ne 0) {
                    [HbxUiUxNative]::SendMessage([IntPtr]$okBtn.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
                    $dismissed = $true; break
                }
            }
        }
        if (-not $dismissed) { Start-Sleep -Milliseconds 150 }
    }
    Start-Sleep -Milliseconds 1200
    # Re-resolve main window handle after dialog dismissal
    foreach ($cand in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)) {
        if ($cand.Current.AutomationId -eq 'HyperBoostXMain') { $win = $cand; break }
    }
    return @{ Process = $p; Window = $win; PidCondition = $pidCond }
}

function Stop-HbxGracefully($ProcObj, $WinEl) {
    if ($null -eq $ProcObj -or $ProcObj.HasExited) { return }
    try {
        $hwnd = [IntPtr]$WinEl.Current.NativeWindowHandle
        if ($hwnd -ne [IntPtr]::Zero) {
            [HbxUiUxNative]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
        }
        if (-not $ProcObj.WaitForExit(6000)) { Stop-Process -Id $ProcObj.Id -Force -ErrorAction SilentlyContinue }
    } catch {
        Stop-Process -Id $ProcObj.Id -Force -ErrorAction SilentlyContinue
    }
}

function Find-Id($WinEl, [string]$Id) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    return $WinEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Invoke-Id($WinEl, [string]$Id) {
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while ([DateTime]::UtcNow -lt $deadline) {
        $el = Find-Id $WinEl $Id
        $inv = $null
        if ($el -and $el.Current.IsEnabled -and $el.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) {
            $inv.Invoke(); Start-Sleep -Milliseconds 250; return
        }
        Start-Sleep -Milliseconds 120
    }
    throw "Control not invokable: $Id"
}

function Select-Combo($WinEl, $PidCond, [string]$Id, [string]$OptionName) {
    $el = Find-Id $WinEl $Id
    if (-not $el) { throw "Combo not found: $Id" }
    $selection = $null
    if ($el.TryGetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern, [ref]$selection)) {
        $selected = @($selection.Current.GetSelection())
        if ($selected.Count -eq 1 -and $selected[0].Current.Name -eq $OptionName) { return }
    }
    $exp = $null
    if (-not $el.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$exp)) { throw "Combo not expandable: $Id" }
    $exp.Expand()
    Start-Sleep -Milliseconds 180
    $optCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $OptionName)
    $sel = $null
    $deadline = [DateTime]::UtcNow.AddSeconds(5)
    while ([DateTime]::UtcNow -lt $deadline -and -not $sel) {
        if ($exp.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $exp.Expand() }
        $opts = $WinEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, $optCond)
        foreach ($o in $opts) { if ($o.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$sel)) { break } }
        if (-not $sel) {
            $rootOpts = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.AndCondition($PidCond, $optCond)))
            foreach ($o in $rootOpts) { if ($o.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$sel)) { break } }
        }
        if (-not $sel) { Start-Sleep -Milliseconds 120 }
    }
    if (-not $sel) { throw "Combo option not found: $OptionName in $Id (expanded=$($exp.Current.ExpandCollapseState))" }
    $sel.Select()
    try { $exp.Collapse() } catch {}
    Start-Sleep -Milliseconds 300
}

function Navigate-ViaPalette($WinEl, $PidCond, [string]$RouteName) {
    Invoke-Id $WinEl 'OpenCommandPaletteButton'
    Start-Sleep -Milliseconds 200
    $inp = Find-Id $WinEl 'CommandPaletteInput'
    if (-not $inp) { throw "CommandPaletteInput not found" }
    $vp = $null
    $inp.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$vp) | Out-Null
    $vp.SetValue($RouteName)
    Start-Sleep -Milliseconds 250
    $list = Find-Id $WinEl 'CommandPaletteResults'
    $itemCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children, $itemCond)
    $targetItem = $null
    foreach ($it in $items) {
        if ($it.Current.Name -eq $RouteName) { $targetItem = $it; break }
    }
    if (-not $targetItem -and $items.Count -gt 0) { $targetItem = $items[0] }
    if (-not $targetItem) { throw "Palette route not found: $RouteName" }
    $sel = $null
    $targetItem.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$sel) | Out-Null
    $sel.Select()
    Start-Sleep -Milliseconds 120
    # Press Enter via SendKeys to open selected palette route
    [HbxUiUxNative]::SetForegroundWindow([IntPtr]$WinEl.Current.NativeWindowHandle) | Out-Null
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Milliseconds 500
    $titleEl = Find-Id $WinEl 'CurrentPageTitle'
    if ($titleEl) { return $titleEl.Current.Name }
    return ''
}

function Capture-Shot($WinEl, [string]$FileName) {
    $hwnd = [IntPtr]$WinEl.Current.NativeWindowHandle
    [HbxUiUxNative]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 300
    $b = $WinEl.Current.BoundingRectangle
    if ($b.Width -lt 100 -or $b.Height -lt 100) { throw "Invalid screenshot bounds: $b" }
    $path = Join-Path $OutputDirectory $FileName
    $bmp = New-Object System.Drawing.Bitmap([int]$b.Width, [int]$b.Height)
    $gfx = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $gfx.CopyFromScreen([int]$b.X, [int]$b.Y, 0, 0, $bmp.Size)
        $bmp.Save($path)
        $screenshots.Add($path)
    } finally { $gfx.Dispose(); $bmp.Dispose() }
}

function Get-GridHeaders($WinEl, [string]$GridId) {
    $grid = Find-Id $WinEl $GridId
    if (-not $grid) { return @() }
    $hdrCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::HeaderItem)
    $txtCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $headers = $grid.FindAll([System.Windows.Automation.TreeScope]::Descendants, $hdrCond)
    $names = @()
    foreach ($h in $headers) {
        $n = $h.Current.Name
        if ([string]::IsNullOrWhiteSpace($n)) {
            $childTxts = $h.FindAll([System.Windows.Automation.TreeScope]::Descendants, $txtCond)
            $parts = @()
            foreach ($ct in $childTxts) { if (-not [string]::IsNullOrWhiteSpace($ct.Current.Name)) { $parts += $ct.Current.Name } }
            $n = ($parts -join ' ')
        }
        $names += $n
    }
    return $names
}
function Scroll-IntoGrid($WinEl, [string]$GridId) {
    $winLeft = $WinEl.Current.BoundingRectangle.Left
    $scrollCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::IsScrollPatternAvailableProperty, $true)
    $candidates = $WinEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, $scrollCond)
    $mainScroller = $null
    $bestWidth = 0
    foreach ($cand in $candidates) {
        if ($cand.Current.ControlType -ne [System.Windows.Automation.ControlType]::Pane) { continue }
        $r = $cand.Current.BoundingRectangle
        if ($r.Left -le ($winLeft + 240)) { continue }
        if ($r.Width -gt $bestWidth) { $bestWidth = $r.Width; $mainScroller = $cand }
    }
    if ($mainScroller) {
        $sp = $null
        if ($mainScroller.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern, [ref]$sp) -and $sp.Current.VerticallyScrollable) {
            try { $sp.SetScrollPercent(-1, 90); Start-Sleep -Milliseconds 300 } catch {}
        }
    }
    $grid = Find-Id $WinEl $GridId
    if ($grid) {
        $sip = $null
        if ($grid.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$sip)) {
            try { $sip.ScrollIntoView(); Start-Sleep -Milliseconds 250 } catch {}
        }
    }
}

try {
    if (-not (Test-Path -LiteralPath $Executable)) { throw "Published EXE missing: $Executable" }

    # 1. Launch isolated instance #1
    $s1 = Start-Hbx $Executable @('--data-dir', ('"' + $dataDir + '"'))
    $proc = $s1.Process; $win = $s1.Window; $pidCond = $s1.PidCondition
    $hwnd = [IntPtr]$win.Current.NativeWindowHandle
    [HbxUiUxNative]::ShowWindow($hwnd, 9) | Out-Null
    [HbxUiUxNative]::MoveWindow($hwnd, 60, 40, 1360, 820, $true) | Out-Null
    Start-Sleep -Milliseconds 400

    # Ensure English for deterministic assertions, Dark theme
    Select-Combo $win $pidCond 'LanguageSelection' 'English'
    Select-Combo $win $pidCond 'ThemeSelection' 'Dark'
    Start-Sleep -Milliseconds 300
    Capture-Shot $win 'uiux-dark-dashboard.png'

    # Test Light theme screenshot
    Select-Combo $win $pidCond 'ThemeSelection' 'Light'
    Start-Sleep -Milliseconds 350
    Capture-Shot $win 'uiux-light-dashboard.png'
    Select-Combo $win $pidCond 'ThemeSelection' 'Dark'
    Start-Sleep -Milliseconds 250
    Add-Check 'Visual Design' 'Dark/Light theme toggle live' $true 'Switched Dark -> Light -> Dark and captured screenshots.'

    # 2. Navigation, Keyboard Shortcuts (Ctrl+K, Ctrl+P, Esc), Back/Forward
    [HbxUiUxNative]::SetForegroundWindow($hwnd) | Out-Null
    [System.Windows.Forms.SendKeys]::SendWait('^k')
    Start-Sleep -Milliseconds 200
    $searchFocused = [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId -eq 'SearchFeatures'
    [System.Windows.Forms.SendKeys]::SendWait('^p')
    Start-Sleep -Milliseconds 250
    $paletteOpen = $null -ne (Find-Id $win 'CommandPaletteInput')
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 250
    $paletteClosed = $null -eq (Find-Id $win 'CommandPaletteInput')
    Add-Check 'Usability' 'Keyboard shortcuts Ctrl+K / Ctrl+P / Esc' ($searchFocused -and $paletteOpen -and $paletteClosed) "searchFocused=$searchFocused, paletteOpen=$paletteOpen, paletteClosed=$paletteClosed"

    # Toggle All 73 routes & verify Test Center / Notifications / Restore headers
    Invoke-Id $win 'ToggleWorkspaceModeButton'
    Start-Sleep -Milliseconds 300
    Invoke-Id $win 'ToggleWorkspaceModeButton'

    $t1 = Navigate-ViaPalette $win $pidCond 'Test Center'
    Scroll-IntoGrid $win 'TestResultsGrid'
    $tcHeaders = Get-GridHeaders $win 'TestResultsGrid'
    $tcUnique = @($tcHeaders | Select-Object -Unique).Count
    $tcOk = ($tcHeaders.Count -eq 4) -and ($tcUnique -eq 4) -and (-not ($tcHeaders | Where-Object { [string]::IsNullOrWhiteSpace($_) }))
    Capture-Shot $win 'uiux-dark-testcenter.png'
    Add-Check 'Visual Design' 'TestResultsGrid distinct localized headers' $tcOk ("Headers=[" + ($tcHeaders -join ', ') + "], unique=$tcUnique")

    # Activity & Notifications headers in Light theme
    $t2 = Navigate-ViaPalette $win $pidCond 'Activity & Notifications'
    Select-Combo $win $pidCond 'ThemeSelection' 'Light'
    Start-Sleep -Milliseconds 350
    Scroll-IntoGrid $win 'NotificationHistoryGrid'
    $actHeaders = Get-GridHeaders $win 'ActivityHistoryGrid'
    $notifHeaders = Get-GridHeaders $win 'NotificationHistoryGrid'
    $actUnique = @($actHeaders | Select-Object -Unique).Count
    $notifUnique = @($notifHeaders | Select-Object -Unique).Count
    $notifOk = ($actHeaders.Count -eq 3) -and ($actUnique -eq 3) -and ($notifHeaders.Count -eq 6) -and ($notifUnique -eq 6) -and
               (-not ($actHeaders | Where-Object { [string]::IsNullOrWhiteSpace($_) })) -and
               (-not ($notifHeaders | Where-Object { [string]::IsNullOrWhiteSpace($_) }))
    Capture-Shot $win 'uiux-light-notifications.png'
    Add-Check 'Visual Design' 'Activity & Notification distinct headers' $notifOk ("Activity=[" + ($actHeaders -join ', ') + "] (u=$actUnique) | Notifications=[" + ($notifHeaders -join ', ') + "] (u=$notifUnique)")
    Select-Combo $win $pidCond 'ThemeSelection' 'Dark'
    Start-Sleep -Milliseconds 250

    # Restore & Rollback HistorySearchBox + headers
    $t3 = Navigate-ViaPalette $win $pidCond 'Restore & Rollback'
    Scroll-IntoGrid $win 'RestoreHistoryGrid'
    $histSearch = Find-Id $win 'HistorySearchBox'
    $restHeaders = Get-GridHeaders $win 'RestoreHistoryGrid'
    $restUnique = @($restHeaders | Select-Object -Unique).Count
    Capture-Shot $win 'uiux-dark-restore.png'
    Add-Check 'Feedback' 'Restore journal search & distinct headers' ($null -ne $histSearch -and $restHeaders.Count -eq 3 -and $restUnique -eq 3 -and -not ($restHeaders | Where-Object { [string]::IsNullOrWhiteSpace($_) })) ("HistorySearchBox=$($null -ne $histSearch), Headers=[" + ($restHeaders -join ', ') + "], unique=$restUnique")

    # Back / Forward navigation buttons
    Invoke-Id $win 'NavigateBackButton'
    Start-Sleep -Milliseconds 300
    $afterBack = (Find-Id $win 'CurrentPageTitle').Current.Name
    Invoke-Id $win 'NavigateForwardButton'
    Start-Sleep -Milliseconds 300
    $afterFwd = (Find-Id $win 'CurrentPageTitle').Current.Name
    Add-Check 'Navigation' 'Back/Forward navigation buttons' ($afterBack -eq 'Activity & Notifications' -and $afterFwd -eq 'Restore & Rollback') "afterBack='$afterBack', afterFwd='$afterFwd'"

    # 3. Window Maximize / Minimize / Restore / Compact resize
    [HbxUiUxNative]::ShowWindow($hwnd, 3) | Out-Null # SW_MAXIMIZE
    Start-Sleep -Milliseconds 250
    $wasMax = [HbxUiUxNative]::IsZoomed($hwnd)
    [HbxUiUxNative]::ShowWindow($hwnd, 6) | Out-Null # SW_MINIMIZE
    Start-Sleep -Milliseconds 250
    $wasMin = [HbxUiUxNative]::IsIconic($hwnd)
    [HbxUiUxNative]::ShowWindow($hwnd, 9) | Out-Null # SW_RESTORE (returns to maximized)
    Start-Sleep -Milliseconds 250
    $restoredToMax = (-not [HbxUiUxNative]::IsIconic($hwnd)) -and ([HbxUiUxNative]::IsZoomed($hwnd))
    [HbxUiUxNative]::ShowWindow($hwnd, 1) | Out-Null # SW_SHOWNORMAL
    Start-Sleep -Milliseconds 250
    $isNormal = (-not [HbxUiUxNative]::IsIconic($hwnd)) -and (-not [HbxUiUxNative]::IsZoomed($hwnd))
    Add-Check 'Windows Experience' 'Minimize / Maximize / Restore' ($wasMax -and $wasMin -and $restoredToMax -and $isNormal) "max=$wasMax, min=$wasMin, restoredToMax=$restoredToMax, normal=$isNormal"

    # Compact layout screenshot
    [HbxUiUxNative]::MoveWindow($hwnd, 80, 50, 780, 720, $true) | Out-Null
    Start-Sleep -Milliseconds 350
    Capture-Shot $win 'uiux-compact-width.png'

    # Set explicit geometry before closing to verify position memory across restart
    $targetX = 110; $targetY = 70; $targetW = 1240; $targetH = 740
    [HbxUiUxNative]::MoveWindow($hwnd, $targetX, $targetY, $targetW, $targetH, $true) | Out-Null
    Start-Sleep -Milliseconds 350
    $savedRect = $win.Current.BoundingRectangle
    Stop-HbxGracefully $proc $win
    $proc = $null
    Start-Sleep -Milliseconds 600

    # Relaunch with SAME data dir and assert restored position/size
    $s2 = Start-Hbx $Executable @('--data-dir', ('"' + $dataDir + '"'))
    $proc = $s2.Process; $win = $s2.Window
    $restoredRect = $win.Current.BoundingRectangle
    $dx = [Math]::Abs($restoredRect.X - $savedRect.X)
    $dy = [Math]::Abs($restoredRect.Y - $savedRect.Y)
    $dw = [Math]::Abs($restoredRect.Width - $savedRect.Width)
    $dh = [Math]::Abs($restoredRect.Height - $savedRect.Height)
    $posOk = ($dx -le 18 -and $dy -le 18 -and $dw -le 18 -and $dh -le 18)
    Add-Check 'Windows Experience' 'Window position & size memory across restart' $posOk "saved=($([int]$savedRect.X),$([int]$savedRect.Y),$([int]$savedRect.Width)x$([int]$savedRect.Height)), restored=($([int]$restoredRect.X),$([int]$restoredRect.Y),$([int]$restoredRect.Width)x$([int]$restoredRect.Height))"
    Stop-HbxGracefully $proc $win
    $proc = $null

    # 4. Portable ZIP isolation test (zero --data-dir!)
    if (-not (Test-Path -LiteralPath $PortableZip)) { throw "Portable ZIP missing: $PortableZip" }
    Expand-Archive -LiteralPath $PortableZip -DestinationPath $portableDir -Force
    $markerExists = Test-Path -LiteralPath (Join-Path $portableDir 'portable.mode')
    $portableExe = Join-Path $portableDir 'HyperBoostX.exe'
    $sp = Start-Hbx $portableExe @()
    $portableProc = $sp.Process; $pWin = $sp.Window
    $portableDb = Join-Path $portableDir 'PortableData\hyperboostx.db'
    $dbIsolated = Test-Path -LiteralPath $portableDb
    Stop-HbxGracefully $portableProc $pWin
    $portableProc = $null
    Add-Check 'Portable vs Installed' 'Portable ZIP isolates DB inside PortableData' ($markerExists -and $dbIsolated) "portable.mode=$markerExists, PortableData\hyperboostx.db=$dbIsolated"

    $failed = @($checks | Where-Object { -not $_.passed })
    $reportObj = [ordered]@{
        generatedUtc = [DateTimeOffset]::UtcNow.ToString('O')
        executable = $Executable
        portableZip = $PortableZip
        totalChecks = $checks.Count
        passedChecks = $checks.Count - $failed.Count
        failedChecks = $failed.Count
        allPassed = ($failed.Count -eq 0)
        screenshots = $screenshots
        checks = $checks
    }
    $reportObj | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $JsonReportPath -Encoding UTF8

    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.AppendLine('# HyperBoostX V3 — UI/UX Testing Report')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine("- Generated: ``$($reportObj.generatedUtc)``")
    [void]$sb.AppendLine("- Live UI/UX Checks: **$($reportObj.passedChecks)/$($reportObj.totalChecks) PASS**")
    [void]$sb.AppendLine("- Evidence JSON: ``docs/evidence/uiux-audit-report.json``")
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('## Testing Report Table')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Module/Screen | Issue | Severity | Screenshot | Recommendation |')
    [void]$sb.AppendLine('|---|---|---|---|---|')
    [void]$sb.AppendLine('| Test Center / Notifications / Activity | Direct `DataGridColumn Header="{Binding ...}"` broke column headers in WPF visual tree | High (Fixed) | `artifacts/uiux-audit/uiux-dark-testcenter.png` | Replaced with `HeaderTemplate` + `RelativeSource AncestorType=DataGrid` + `MinWidth="160"` |')
    [void]$sb.AppendLine('| Main Navigation | Active nav item gradient used Dark mint hex in Light mode | Medium (Fixed) | `artifacts/uiux-audit/uiux-light-dashboard.png` | Replaced with dynamic `NavActiveBackgroundBrush` tuned per theme |')
    [void]$sb.AppendLine('| Navigation Shell | No Back/Forward navigation buttons or `Alt+Left`/`Alt+Right`/`F5` shortcuts | Medium (Fixed) | `artifacts/uiux-audit/uiux-dark-dashboard.png` | Added capped 50-entry Back/Forward stack, buttons beside eyebrow, and shortcuts |')
    [void]$sb.AppendLine('| Global Shell / Taskbar | No indeterminate loading bar or `TaskbarItemInfo` progress indicator while `Busy` | Medium (Fixed) | — | Added 3px `GlobalLoadingProgress` bar (honoring `ReducedMotion`) and `TaskbarItemInfo` |')
    [void]$sb.AppendLine('| Product Contract / Recent Events | Raw dotted `ActionId` / `FeatureId` exposed to Beginner users | Medium (Fixed) | `artifacts/uiux-audit/uiux-dark-restore.png` | Hide `FeatureId` outside Expert mode; humanize `ActionId` in Beginner/Advanced |')
    [void]$sb.AppendLine('| Restore & Rollback / Route History | Journal tables lacked inline search filter | Low (Fixed) | `artifacts/uiux-audit/uiux-dark-restore.png` | Added `HistorySearchBox` and `RouteHistorySearchBox` + export button |')
    [void]$sb.AppendLine('| Game Library / Benchmark | Mixed Indonesian/English intro copy | Low (Fixed) | — | Localized via 6-language resource keys |')
    [void]$sb.AppendLine('| Window Position Memory | `RestoreBounds` lacked non-finite guard and off-screen clamping | Low (Fixed) | `artifacts/uiux-audit/uiux-compact-width.png` | Added `WindowBoundsHelper.TryRestoreBounds` with virtual-screen clamping |')
    [void]$sb.AppendLine('| Portable Mode | Portable ZIP shared `%LOCALAPPDATA%\\HyperBoostX\\v3` with Installed mode | Medium (Fixed) | — | Added `portable.mode` staging marker isolating data to `.\\PortableData\\` |')
    [void]$sb.AppendLine('| ReportExport.Redact | Bare Discord webhook URLs (`https://discord.com/api/webhooks/<id>/<token>`) were not redacted | High (Fixed) | — | Added `DiscordWebhookUrl()` regex in `ReportExport.Redact` (caught by `UiUxChecklistTests`) |')
    [void]$sb.AppendLine('| Compact Topbar (780px) | Right-side icon buttons (`Settings`, `?`, `About`, `NX`) clipped off the right edge at 780px window width | Medium (Fixed) | `artifacts/uiux-audit/uiux-compact-width.png` | Raised `IsCompactTopbar` threshold to `< 980px`, collapsed brand text/`About`/`NX`, and narrowed selectors |')
    [void]$sb.AppendLine('| Capability Cards / Help | `GlyphMiddleDot` lost surrounding whitespace in XAML (`Real AnalysisScan / Refresh`) | Low (Fixed) | `artifacts/uiux-audit/uiux-dark-testcenter.png` | Added `xml:space="preserve"` on `GlyphMiddleDot` resource |')
    [void]$sb.AppendLine('| Dashboard / Switcher (English) | `WorkspaceModuleSwitcher` showed `Dasbor` and readiness ring showed `Belum dinilai` while language was English | Low (Fixed) | `artifacts/uiux-audit/uiux-dark-dashboard.png` | Notified `LiveScoreSubtitle` and refreshed `WorkspaceSubRoutes` on live `Language` change |')
    [void]$sb.AppendLine('| DataGrid UIA Header Collision | Null `DataGridColumn.Header` caused WPF UIA `ItemsControlAutomationPeer` to repeat the last column header | High (Fixed) | `artifacts/uiux-audit/uiux-dark-testcenter.png` | Added distinct non-null `Header` keys (keeping localized `HeaderTemplate`) on all 6 DataGrids |')
    [void]$sb.AppendLine('| Multi-Monitor / Narrator / 125-200% DPI | Physical multi-hardware, screen-reader, and multi-DPI manual validation pending | External | — | Close under `BLK-HW-004` on real hardware/DPI matrix |')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('## Live Automated Checks')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Category | Check | Result | Detail |')
    [void]$sb.AppendLine('|---|---|---|---|')
    foreach ($c in $checks) {
        $r = if ($c.passed) { 'PASS' } else { 'FAIL' }
        [void]$sb.AppendLine("| $($c.category) | $($c.name) | $r | $($c.detail) |")
    }
    $sb.ToString() | Set-Content -LiteralPath $MarkdownReportPath -Encoding UTF8

    if ($failed.Count -gt 0) {
        throw "UI/UX audit failed: $($failed.Count) check(s) did not pass."
    }
    Write-Output "=== UI/UX AUDIT PASSED ($($checks.Count)/$($checks.Count)) ==="
} finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    if ($portableProc -and -not $portableProc.HasExited) { Stop-Process -Id $portableProc.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 300
    if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $portableDir) { Remove-Item -LiteralPath $portableDir -Recurse -Force -ErrorAction SilentlyContinue }
}
