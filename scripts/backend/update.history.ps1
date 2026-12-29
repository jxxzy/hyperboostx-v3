param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$max = 40; $rawM = Get-HbxParam $in 'MaxEntries' '40'; if ($rawM -match '^\d+$') { $max = [Math]::Min([Math]::Max([int]$rawM, 1), 150) }
try {
    $session = New-Object -ComObject 'Microsoft.Update.Session'
    $searcher = $session.CreateUpdateSearcher()
    $tot = $searcher.GetTotalHistoryCount()
    $take = [Math]::Min($tot, $max)
    $hist = @()
    if ($take -gt 0) {
        foreach ($h in $searcher.QueryHistory(0, $take)) {
            $hist += [ordered]@{ date = $h.Date.ToString('o'); title = $h.Title; resultCode = [int]$h.ResultCode; hresult = "0x$(([uint32]$h.HResult).ToString('X8'))" }
        }
    }
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'WUA.History' -Before 'Read-only' -After "$($hist.Count) entries" -Verified $true -RollbackAvailable $false -Message "WUA history returned $($hist.Count) entry/entries (total $tot)." -Data $hist
} catch {
    Write-HbxResult -Success $false -ExitCode 20 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'WUA.History' -Message "WUA history unavailable: $($_.Exception.Message)"
}
