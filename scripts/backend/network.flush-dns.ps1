param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

Clear-DnsClientCache -ErrorAction Stop
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'DnsClientCache' -Before 'Active cache' -After 'Cleared' -Verified $true -RollbackAvailable $false -Message 'Windows DNS client cache cleared cleanly.'
