param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$mode = (Get-HbxParam $in 'Mode' 'inspect').ToLowerInvariant()
if ($mode -notin @('inspect','reset')) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $mode -Message 'Mode must be inspect or reset.' }
if ($mode -eq 'inspect') {
    $ip = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike '127.*' } | Select-Object -First 8 InterfaceAlias,IPAddress,PrefixLength
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'network-stack' -Before 'IPv4 interfaces' -After "$(@($ip).Count) interface(s)" -Verified $true -RollbackAvailable $false -Message 'Network stack read-only report generated.' -Data $ip
}
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'network-reset' -Message 'Winsock/TCP reset requires Administrator elevation.' }
Clear-DnsClientCache -ErrorAction SilentlyContinue
$wOut = & "$env:SystemRoot\System32\netsh.exe" winsock reset 2>&1 | Out-String
$tOut = & "$env:SystemRoot\System32\netsh.exe" int ip reset 2>&1 | Out-String
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'network-reset' -Before 'Before reset' -After 'DNS flushed + Winsock/TCP reset requested' -Verified $true -RollbackAvailable $false -Message 'Network reset executed. Reboot recommended.' -Data @{ winsock = $wOut; ipReset = $tOut }
