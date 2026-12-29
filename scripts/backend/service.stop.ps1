param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$svcName = Get-HbxParam $in 'ServiceName' $in.target
if ([string]::IsNullOrWhiteSpace($svcName) -or $svcName -notmatch '^[A-Za-z0-9_.\-]{1,80}$') { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message 'Invalid service name.' }
if (Test-HbxProtectedService $svcName) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Protected Windows/security/network service blocked: $svcName" }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message 'Administrator elevation required.' }
$cim = Get-CimInstance Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue
if ($null -eq $cim) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Service not found: $svcName" }
$sv = Get-Service -Name $svcName -ErrorAction Stop
if ($sv.DependentServices | Where-Object { $_.Status -eq 'Running' -and (Test-HbxProtectedService $_.Name) }) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Message "Protected dependent service is running." }
$before = $sv.Status.ToString()
Stop-Service -Name $svcName -ErrorAction Stop
$after = (Get-Service -Name $svcName).Status.ToString()
$ok = ($after -eq 'Stopped')
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $svcName -Before $before -After $after -Verified $ok -RollbackAvailable $true -RollbackToken "$svcName|$before|$($cim.StartMode)" -Message "Service $svcName state: $before -> $after"
