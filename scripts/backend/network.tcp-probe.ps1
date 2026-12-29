param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$hostTarget = (Get-HbxParam $in 'TargetHost' $in.target).Trim()
$portRaw = Get-HbxParam $in 'Port' '443'
if ($hostTarget -notmatch '^[A-Za-z0-9.\-]{1,120}$' -or $portRaw -notmatch '^\d{1,5}$' -or [int]$portRaw -lt 1 -or [int]$portRaw -gt 65535) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $hostTarget -Message 'Invalid host or TCP port.'
}
$client = New-Object System.Net.Sockets.TcpClient
$ar = $client.BeginConnect($hostTarget, [int]$portRaw, $null, $null)
$ok = $ar.AsyncWaitHandle.WaitOne(2500)
if ($ok) { try { $client.EndConnect($ar) } catch { $ok = $false } }
$client.Dispose()
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target "${hostTarget}:${portRaw}" -Before 'Closed' -After ($(if ($ok) {'Connected'} else {'Unreachable'})) -Verified $true -RollbackAvailable $false -Message "TCP probe ${hostTarget}:${portRaw} connected=$ok"
