param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$incl = (Get-HbxParam $in 'IncludeInstalled' 'false').ToLowerInvariant() -eq 'true'
try {
    $session = New-Object -ComObject 'Microsoft.Update.Session'
    $searcher = $session.CreateUpdateSearcher()
    $res = $searcher.Search('IsInstalled=0 and Type=''Software''')
    $items = @()
    foreach ($u in $res.Updates) {
        if ($items.Count -ge 40) { break }
        $items += [ordered]@{ title = $u.Title; kbs = (@($u.KBArticleIDs) -join ','); isDownloaded = [bool]$u.IsDownloaded; severity = [string]$u.MsrcSeverity; rebootRequired = [bool]$u.RebootRequired }
    }
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'WUA' -Before 'Read-only search' -After "$($items.Count) pending updates" -Verified $true -RollbackAvailable $false -Message "WUA enumerated $($items.Count) pending software update(s) (read-only)." -Data $items
} catch {
    Write-HbxResult -Success $false -ExitCode 20 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'WUA' -Message "WUA COM offline/unavailable: $($_.Exception.Message)"
}
