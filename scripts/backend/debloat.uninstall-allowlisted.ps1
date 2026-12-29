param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$full = (Get-HbxParam $in 'PackageFullName' $in.target).Trim()
if ([string]::IsNullOrWhiteSpace($full) -or $full -notmatch '^[A-Za-z0-9._\-~]{3,200}$') { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $full -Message 'Invalid PackageFullName.' }
if (Test-HbxProtectedApp $full) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $full -Message "Protected Windows/Security/Shell/Store package blocked: $full" }
$pkg = Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { $_.PackageFullName -eq $full -or $_.Name -eq $full } | Select-Object -First 1
if ($null -eq $pkg) { Write-HbxResult -Success $false -ExitCode 20 -ActionId $in.actionId -TransactionId $in.transactionId -Target $full -Message "Optional Appx package not installed locally: $full" }
if ($pkg.NonRemovable) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $full -Message "NonRemovable Windows package blocked: $($pkg.Name)" }
Remove-AppxPackage -Package $pkg.PackageFullName -ErrorAction Stop
$check = Get-AppxPackage -Name $pkg.Name -ErrorAction SilentlyContinue
$ok = ($null -eq $check)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $pkg.PackageFullName -Before 'Installed' -After ($(if ($ok) {'Removed'} else {'StillPresent'})) -Verified $ok -RollbackAvailable $false -Message "Removed optional Appx package $($pkg.Name); reinstallable via Microsoft Store if needed."
