param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$name = Get-HbxParam $in 'AdapterName' $in.target
if ([string]::IsNullOrWhiteSpace($name) -or $name -match '[";&|<>]') { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $name -Message 'Invalid AdapterName.' }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $name -Message 'Restart-NetAdapter requires Administrator elevation.' }
$ad = Get-NetAdapter -Name $name -ErrorAction SilentlyContinue
if ($null -eq $ad) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $name -Message "Adapter not found: $name" }
if ($ad.Virtual -or $ad.Name -match 'Loopback|vEthernet|Hyper-V|VMware') { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $name -Message 'Virtual/protected adapter blocked.' }
$before = [string]$ad.Status
Restart-NetAdapter -Name $name -ErrorAction Stop
$after = [string](Get-NetAdapter -Name $name).Status
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $name -Before $before -After $after -Verified $true -RollbackAvailable $true -Message "Restarted network adapter $name ($after)."
