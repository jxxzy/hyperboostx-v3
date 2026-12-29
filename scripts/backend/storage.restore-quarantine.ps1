param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$qPath = Get-HbxParam $in 'QuarantinedPath' ''
$orig = Get-HbxParam $in 'OriginalPath' ''
$expectedSha = Get-HbxParam $in 'ExpectedSha256' ''
if ([string]::IsNullOrWhiteSpace($qPath) -or !(Test-Path -LiteralPath $qPath -PathType Leaf) -or [string]::IsNullOrWhiteSpace($orig)) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $qPath -Message 'Invalid QuarantinedPath or OriginalPath.'
}
if (Test-HbxProtectedPath $orig) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $orig -Message 'Protected restore destination blocked.' }
$actualSha = (Get-HbxSha256 -Path $qPath)
if (-not [string]::IsNullOrWhiteSpace($expectedSha) -and -not $actualSha.Equals($expectedSha, [StringComparison]::OrdinalIgnoreCase)) {
    Write-HbxResult -Success $false -ExitCode 60 -ActionId $in.actionId -TransactionId $in.transactionId -Target $orig -Message 'Quarantine file SHA-256 mismatch; restore aborted.'
}
$parent = Split-Path $orig -Parent; if ($parent -and !(Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
Move-Item -LiteralPath $qPath -Destination $orig -ErrorAction Stop
$ok = (Test-Path -LiteralPath $orig) -and ((Get-HbxSha256 -Path $orig) -eq $actualSha)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {60})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $orig -Before $qPath -After $orig -Verified $ok -RollbackAvailable $false -Message 'Restored file from SHA-256 quarantine.'
