param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$tp = Get-HbxParam $in 'TaskPath' $in.target
if ([string]::IsNullOrWhiteSpace($tp) -or -not $tp.StartsWith('\') -or $tp.Contains('..')) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'Invalid task path.' }
if (Test-HbxProtectedTask $tp) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message "Protected task blocked: $tp" }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'Administrator elevation required.' }
$idx = $tp.LastIndexOf('\'); $folderPath = if ($idx -eq 0) {'\'} else {$tp.Substring(0,$idx)}; $name = $tp.Substring($idx+1)
$svc = New-Object -ComObject 'Schedule.Service'; $svc.Connect()
$t = $svc.GetFolder($folderPath).GetTask($name)
$before = [string]$t.Enabled
$t.Enabled = $false
$after = [string]($svc.GetFolder($folderPath).GetTask($name).Enabled)
$ok = ($after -eq 'False')
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Before $before -After $after -Verified $ok -RollbackAvailable $true -RollbackToken "$tp|$before" -Message "Task $tp enabled=$after"
