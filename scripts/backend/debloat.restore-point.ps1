param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$mode = (Get-HbxParam $in 'Mode' 'inspect').ToLowerInvariant()
$desc = (Get-HbxParam $in 'Description' 'HyperBoostX-v3 Restore Point').Trim()
if ($mode -eq 'inspect') {
    $rps = @(Get-CimInstance -Namespace 'root\default' -ClassName SystemRestore -ErrorAction SilentlyContinue | Select-Object SequenceNumber,Description,CreationTime)
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'SystemRestore' -Before 'Read-only' -After "$($rps.Count) restore points" -Verified $true -RollbackAvailable $false -Message "Enumerated $($rps.Count) restore points." -Data $rps
}
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'SystemRestore' -Message 'Creating a restore point requires Administrator elevation.' }
Checkpoint-Computer -Description $desc -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $desc -Before 'Prior state' -After 'Restore point created' -Verified $true -RollbackAvailable $false -Message "Created System Restore point '$desc'."
