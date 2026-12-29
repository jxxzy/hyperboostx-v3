param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$q = (Get-HbxParam $in 'Query' '').Trim().ToLowerInvariant()
$drv = @(Get-CimInstance Win32_PnPSignedDriver -ErrorAction Stop | Where-Object { $_.DeviceName -and ([string]::IsNullOrWhiteSpace($q) -or $_.DeviceName.ToLowerInvariant().Contains($q)) } | Select-Object -First 200 DeviceName,DriverVersion,DriverProviderName,IsSigned,DeviceClass)
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'Win32_PnPSignedDriver' -Before 'Read-only' -After "$($drv.Count) drivers" -Verified $true -RollbackAvailable $false -Message "Audited $($drv.Count) signed driver entries." -Data $drv
