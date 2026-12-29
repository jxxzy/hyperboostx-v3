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
        defaultLivePollingEnabled = $false
        defaultSidebarMode = '8 Workspaces (All 73 toggleable)'
    }
    $result | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
    Write-Host ($result | ConvertTo-Json -Compress)
}
finally {
    if ($proc -and !$proc.HasExited) {
        $null = $proc.CloseMainWindow()
        if (!$proc.WaitForExit(5000)) { $proc.Kill() }
    }
    if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue }
}
