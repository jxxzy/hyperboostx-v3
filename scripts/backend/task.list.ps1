param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$filter = (Get-HbxParam $in 'FilterState' 'All').Trim().ToLowerInvariant()
$query = (Get-HbxParam $in 'Query' '').Trim().ToLowerInvariant()
try {
    $svc = New-Object -ComObject 'Schedule.Service'
    $svc.Connect()
    $out = New-Object System.Collections.ArrayList
    function Walk-Folder($folder) {
        foreach ($t in $folder.GetTasks(1)) {
            if ($out.Count -ge 200) { return }
            $stateName = switch ([int]$t.State) { 1 {'Disabled'} 2 {'Queued'} 3 {'Ready'} 4 {'Running'} default {'Unknown'} }
            $p = [string]$t.Path
            if (($filter -eq 'all' -or $stateName.ToLowerInvariant() -eq $filter) -and ([string]::IsNullOrWhiteSpace($query) -or $p.ToLowerInvariant().Contains($query))) {
                $null = $out.Add([ordered]@{ path = $p; name = $t.Name; state = $stateName; enabled = [bool]$t.Enabled; lastRun = [string]$t.LastRunTime; nextRun = [string]$t.NextRunTime; lastResult = "0x$(([uint32]$t.LastTaskResult).ToString('X8'))"; protected = (Test-HbxProtectedTask $p) })
            }
        }
        foreach ($sub in $folder.GetFolders(0)) { if ($out.Count -lt 200) { Walk-Folder $sub } }
    }
    Walk-Folder ($svc.GetFolder('\'))
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $in.target -Before "$($out.Count) tasks" -After "$($out.Count) tasks" -Verified $true -RollbackAvailable $false -Message "Enumerated $($out.Count) scheduled tasks." -Data @($out)
} catch {
    Write-HbxResult -Success $false -ExitCode 20 -ActionId $in.actionId -TransactionId $in.transactionId -Target $in.target -Message "Task Scheduler COM error: $($_.Exception.Message)"
}
