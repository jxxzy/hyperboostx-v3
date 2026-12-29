param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$adapter = Get-HbxParam $in 'AdapterName' ''
$preset = (Get-HbxParam $in 'Preset' 'automatic').ToLowerInvariant()
if ([string]::IsNullOrWhiteSpace($adapter) -or $preset -notin @('automatic','cloudflare','google','quad9')) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $adapter -Message 'Invalid AdapterName or Preset.'
}
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $adapter -Message 'DNS configuration requires Administrator elevation.' }
$cur = @((Get-DnsClientServerAddress -InterfaceAlias $adapter -AddressFamily IPv4 -ErrorAction Stop).ServerAddresses) -join ','
if ($preset -eq 'automatic') { Set-DnsClientServerAddress -InterfaceAlias $adapter -ResetServerAddresses -ErrorAction Stop }
else {
    $addrs = switch ($preset) { 'cloudflare' {@('1.1.1.1','1.0.0.1')} 'google' {@('8.8.8.8','8.8.4.4')} 'quad9' {@('9.9.9.9','149.112.112.112')} }
    Set-DnsClientServerAddress -InterfaceAlias $adapter -ServerAddresses $addrs -ErrorAction Stop
}
$now = @((Get-DnsClientServerAddress -InterfaceAlias $adapter -AddressFamily IPv4 -ErrorAction Stop).ServerAddresses) -join ','
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $adapter -Before $cur -After $now -Verified $true -RollbackAvailable $true -RollbackToken "$adapter|$cur" -Message "Updated DNS on $adapter`: $cur -> $now"
