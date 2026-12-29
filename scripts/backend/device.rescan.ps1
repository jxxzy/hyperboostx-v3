param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'pnputil /scan-devices' -Message 'PnP rescan requires Administrator elevation.' }
$out = & "$env:SystemRoot\System32\pnputil.exe" /scan-devices 2>&1 | Out-String
$rc = $LASTEXITCODE
Write-HbxResult -Success ($rc -eq 0) -ExitCode ($(if ($rc -eq 0) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target 'pnputil' -Before 'Scan requested' -After "ExitCode $rc" -Verified ($rc -eq 0) -RollbackAvailable $false -Message "PnP hardware rescan exit=$rc." -Data @{ output = $out }
