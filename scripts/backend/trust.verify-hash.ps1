param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$tp = Get-HbxParam $in 'TargetPath' $in.target
$exp = Get-HbxParam $in 'ExpectedSha256' ''
if ([string]::IsNullOrWhiteSpace($tp) -or !(Test-Path -LiteralPath $tp -PathType Leaf)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'TargetPath file not found.' }
$sha = (Get-HbxSha256 -Path $tp)
$ok = [string]::IsNullOrWhiteSpace($exp) -or $sha.Equals($exp, [StringComparison]::OrdinalIgnoreCase)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {80})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Before $exp -After $sha -Verified $ok -RollbackAvailable $false -Message "SHA-256=$($sha)"
