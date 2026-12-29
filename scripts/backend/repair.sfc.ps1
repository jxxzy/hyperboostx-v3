param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$mode = (Get-HbxParam $in 'Mode' 'verifyonly').ToLowerInvariant()
if ($mode -notin @('verifyonly','scannow')) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $mode -Message 'Mode must be verifyonly or scannow.' }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $mode -Message 'SFC requires Administrator privileges.' }
$arg = if ($mode -eq 'scannow') { '/scannow' } else { '/verifyonly' }
$out = & "$env:SystemRoot\System32\sfc.exe" $arg 2>&1 | Out-String
$rc = $LASTEXITCODE
Write-HbxResult -Success ($rc -eq 0) -ExitCode ($(if ($rc -eq 0) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target "sfc $arg" -Before "Requested" -After "ExitCode $rc" -Verified ($rc -eq 0) -RollbackAvailable $false -Message "SFC $arg completed (exit $rc; reboot may be required if files repaired)." -Data @{ exitCode = $rc; output = $out }
