param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$svcName = Get-HbxParam $in 'ServiceName' $in.target
$mode = Get-HbxParam $in 'StartMode' 'Manual'
if ([string]::IsNullOrWhiteSpace($svcName) -or $svcName -notmatch '^[A-Za-z0-9_.\-]{1,80}$' -or $mode -notin @('Automatic','Manual','Disabled')) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message 'Invalid ServiceName or StartMode.'
}
if (Test-HbxProtectedService $svcName) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Protected service blocked: $svcName" }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message 'Administrator elevation required.' }
$cim = Get-CimInstance Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue
if ($null -eq $cim) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Service not found: $svcName" }
$before = [string]$cim.StartMode
Set-Service -Name $svcName -StartupType $mode -ErrorAction Stop
$after = [string](Get-CimInstance Win32_Service -Filter "Name='$svcName'").StartMode
$expectedCim = if ($mode -eq 'Automatic') { 'Auto' } else { $mode }
$ok = ($after -eq $expectedCim)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Before $before -After $after -Verified $ok -RollbackAvailable $true -RollbackToken "$svcName|$($cim.State)|$before" -Message "Startup mode $svcName`: $before -> $after"
