param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$wuSvc = Get-Service -Name 'wuauserv' -ErrorAction SilentlyContinue
$rebootKey = Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired'
$cbsReboot = Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending'
$data = [ordered]@{ wuauserv = $(if ($wuSvc) {$wuSvc.Status.ToString()} else {'Missing'}); wuRebootRequired = $rebootKey; cbsRebootPending = $cbsReboot }
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'WindowsUpdateHealth' -Before 'Read-only' -After "wuauserv=$($data.wuauserv) reboot=$($rebootKey -or $cbsReboot)" -Verified $true -RollbackAvailable $false -Message 'Collected Windows Update service & pending reboot flags.' -Data $data
