param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$hostTarget = (Get-HbxParam $in 'TargetHost' $in.target).Trim()
if ($hostTarget -notmatch '^[A-Za-z0-9.\-]{1,120}$') { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $hostTarget -Message 'Invalid hostname or IP.' }
$hops = 10; $rawH = Get-HbxParam $in 'MaxHops' '10'; if ($rawH -match '^\d+$') { $hops = [Math]::Min([Math]::Max([int]$rawH, 1), 16) }
$out = & "$env:SystemRoot\System32\tracert.exe" -d -h $hops -w 600 $hostTarget 2>&1 | Out-String
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $hostTarget -Before "MaxHops $hops" -After 'Trace complete' -Verified $true -RollbackAvailable $false -Message "Traceroute finished for $hostTarget." -Data @{ output = $out }
