param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'DISM /RestoreHealth' -Message 'DISM /RestoreHealth requires Administrator privileges.' }
$out = & "$env:SystemRoot\System32\Dism.exe" /Online /Cleanup-Image /RestoreHealth 2>&1 | Out-String
$rc = $LASTEXITCODE
Write-HbxResult -Success ($rc -eq 0) -ExitCode ($(if ($rc -eq 0) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target 'DISM /RestoreHealth' -Before 'Component store repair' -After "ExitCode $rc" -Verified ($rc -eq 0) -RollbackAvailable $false -Message "DISM /RestoreHealth exit=$rc. Reboot may be required." -Data @{ exitCode = $rc; output = $out }
