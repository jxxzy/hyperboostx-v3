param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dl = (Get-HbxParam $in 'DriveLetter' 'C:').Trim()
if ($dl -notmatch '^[A-Za-z]:$') { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dl -Message 'DriveLetter must be like C:.' }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dl -Message 'CHKDSK requires Administrator privileges.' }
$out = & "$env:SystemRoot\System32\chkdsk.exe" $dl 2>&1 | Out-String
$rc = $LASTEXITCODE
Write-HbxResult -Success ($rc -eq 0) -ExitCode ($(if ($rc -eq 0) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $dl -Before 'Read-only volume scan' -After "ExitCode $rc" -Verified ($rc -eq 0) -RollbackAvailable $false -Message "CHKDSK $dl read-only exit=$rc" -Data @{ exitCode = $rc; output = $out }
