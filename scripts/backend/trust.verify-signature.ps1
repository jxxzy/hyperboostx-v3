param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$tp = Get-HbxParam $in 'TargetPath' $in.target
if ([string]::IsNullOrWhiteSpace($tp) -or !(Test-Path -LiteralPath $tp -PathType Leaf)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'TargetPath file not found.' }
$sig = Get-AuthenticodeSignature -LiteralPath $tp
$signer = if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { 'None' }
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Before 'Unchecked' -After $sig.Status.ToString() -Verified $true -RollbackAvailable $false -Message "Authenticode: $($sig.Status) · Signer: $signer" -Data @{ status = $sig.Status.ToString(); signer = $signer }
