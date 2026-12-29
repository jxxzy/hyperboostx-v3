param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$svcName = Get-HbxParam $in 'ServiceName' $in.target
$priorState = Get-HbxParam $in 'PriorState' ''
$priorMode = Get-HbxParam $in 'PriorStartMode' ''
if ([string]::IsNullOrWhiteSpace($svcName) -or $svcName -notmatch '^[A-Za-z0-9_.\-]{1,80}$') { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message 'Invalid service name.' }
if (Test-HbxProtectedService $svcName) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Protected service blocked: $svcName" }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message 'Administrator elevation required.' }
$cim = Get-CimInstance Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue
if ($null -eq $cim) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Service not found." }
$before = "$($cim.State)|$($cim.StartMode)"
if ($priorMode -in @('Auto','Automatic','Manual','Disabled')) {
    $psMode = if ($priorMode -eq 'Auto') { 'Automatic' } else { $priorMode }
    Set-Service -Name $svcName -StartupType $psMode -ErrorAction Stop
}
if ($priorState -eq 'Running') { Start-Service -Name $svcName -ErrorAction Stop }
elseif ($priorState -eq 'Stopped') { Stop-Service -Name $svcName -ErrorAction Stop }
$now = Get-CimInstance Win32_Service -Filter "Name='$svcName'"
$after = "$($now.State)|$($now.StartMode)"
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Before $before -After $after -Verified $true -RollbackAvailable $false -Message "Restored service $svcName."
