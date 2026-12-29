param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$appName = (Get-HbxParam $in 'AppName' $in.target).Trim()
if ([string]::IsNullOrWhiteSpace($appName) -or $appName.Length -lt 3 -or $appName -match '[\\/:*?"<>|]') {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $appName -Message 'Invalid AppName token for leftover scan.'
}
if (Test-HbxProtectedApp $appName) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $appName -Message "Protected app token blocked from leftover scan: $appName" }
$roots = @($env:LOCALAPPDATA, $env:APPDATA) | Where-Object { $_ -and (Test-Path $_) }
$hits = @()
foreach ($r in $roots) {
    $hits += Get-ChildItem -LiteralPath $r -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like "*$appName*" } | Select-Object -First 20 FullName,Name
}
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $appName -Before 'Read-only scan' -After "$($hits.Count) candidate folder(s)" -Verified $true -RollbackAvailable $false -Message "Scanned AppData leftovers for '$appName' (read-only; nothing deleted)." -Data @($hits | ForEach-Object { $_.FullName })
