param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$tp = Get-HbxParam $in 'TargetPath' $in.target
if ([string]::IsNullOrWhiteSpace($tp) -or !(Test-Path -LiteralPath $tp)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'TargetPath not found.' }
$acl = Get-Acl -LiteralPath $tp
$attrs = (Get-Item -LiteralPath $tp -Force).Attributes
$reparse = [bool]($attrs -band [IO.FileAttributes]::ReparsePoint)
Write-HbxResult -Success (-not $reparse) -ExitCode ($(if ($reparse) {80} else {0})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Before 'ACL inspect' -After "Owner=$($acl.Owner) Reparse=$reparse" -Verified (-not $reparse) -RollbackAvailable $false -Message "Owner=$($acl.Owner), AccessRules=$($acl.Access.Count), ReparsePoint=$reparse"
