param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'DISM /CheckHealth' -Message 'DISM requires Administrator privileges.' }
$out = & "$env:SystemRoot\System32\Dism.exe" /Online /Cleanup-Image /CheckHealth 2>&1 | Out-String
$rc = $LASTEXITCODE
Write-HbxResult -Success ($rc -eq 0) -ExitCode ($(if ($rc -eq 0) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target 'DISM /CheckHealth' -Before 'Read-only check' -After "ExitCode $rc" -Verified ($rc -eq 0) -RollbackAvailable $false -Message "DISM /CheckHealth exit=$rc" -Data @{ exitCode = $rc; output = $out }
