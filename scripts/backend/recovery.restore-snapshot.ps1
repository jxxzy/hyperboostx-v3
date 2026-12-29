param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$snapPath = Get-HbxParam $in 'SnapshotPath' $in.target
if ([string]::IsNullOrWhiteSpace($snapPath) -or !(Test-Path -LiteralPath $snapPath -PathType Leaf)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $snapPath -Message 'Snapshot file not found.' }
$snap = Get-Content -LiteralPath $snapPath -Raw | ConvertFrom-Json
if ($null -eq $snap -or $snap.schemaVersion -ne 1) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $snapPath -Message 'Unsupported snapshot schema.' }
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $snapPath -Before 'Snapshot parsed' -After "Power=$($snap.powerScheme)" -Verified $true -RollbackAvailable $true -Message 'Snapshot validated cleanly for restore.'
