param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$targetFile = Get-HbxParam $in 'TargetFile' ''
$trustedSrc = Get-HbxParam $in 'TrustedSourceFile' ''
$expSha = Get-HbxParam $in 'ExpectedSha256' ''
if ([string]::IsNullOrWhiteSpace($targetFile) -or [string]::IsNullOrWhiteSpace($trustedSrc) -or !(Test-Path -LiteralPath $trustedSrc -PathType Leaf) -or [string]::IsNullOrWhiteSpace($expSha)) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $targetFile -Message 'TargetFile, TrustedSourceFile, and ExpectedSha256 are required.'
}
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $targetFile -Message 'Trusted binary replacement requires elevation.' }
$srcSha = (Get-HbxSha256 -Path $trustedSrc)
if (-not $srcSha.Equals($expSha, [StringComparison]::OrdinalIgnoreCase)) { Write-HbxResult -Success $false -ExitCode 80 -ActionId $in.actionId -TransactionId $in.transactionId -Target $trustedSrc -Message 'TrustedSourceFile SHA-256 mismatch.' }
$bak = "$targetFile.bak.$($in.transactionId)"
if (Test-Path -LiteralPath $targetFile) { Copy-Item -LiteralPath $targetFile -Destination $bak -Force }
Copy-Item -LiteralPath $trustedSrc -Destination $targetFile -Force
$afterSha = (Get-HbxSha256 -Path $targetFile)
$ok = $afterSha.Equals($expSha, [StringComparison]::OrdinalIgnoreCase)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $targetFile -Before $bak -After $afterSha -Verified $ok -RollbackAvailable $true -RollbackToken $bak -Message 'Repaired target file from verified source package.'
