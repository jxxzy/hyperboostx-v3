param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$adapter = Get-HbxParam $in 'AdapterName' ''
$prior = Get-HbxParam $in 'PriorServers' ''
if ([string]::IsNullOrWhiteSpace($adapter)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $adapter -Message 'AdapterName required.' }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $adapter -Message 'DNS restore requires Administrator elevation.' }
$cur = @((Get-DnsClientServerAddress -InterfaceAlias $adapter -AddressFamily IPv4 -ErrorAction Stop).ServerAddresses) -join ','
if ([string]::IsNullOrWhiteSpace($prior)) { Set-DnsClientServerAddress -InterfaceAlias $adapter -ResetServerAddresses -ErrorAction Stop }
else { Set-DnsClientServerAddress -InterfaceAlias $adapter -ServerAddresses ($prior -split ',') -ErrorAction Stop }
$now = @((Get-DnsClientServerAddress -InterfaceAlias $adapter -AddressFamily IPv4 -ErrorAction Stop).ServerAddresses) -join ','
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $adapter -Before $cur -After $now -Verified $true -RollbackAvailable $false -Message "Restored DNS on $adapter."
