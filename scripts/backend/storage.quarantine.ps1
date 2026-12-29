param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$file = Get-HbxParam $in 'FilePath' $in.target
$qRoot = Get-HbxParam $in 'QuarantineRoot' ''
if ([string]::IsNullOrWhiteSpace($file) -or !(Test-Path -LiteralPath $file -PathType Leaf) -or [string]::IsNullOrWhiteSpace($qRoot)) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $file -Message 'Valid FilePath and QuarantineRoot are required.'
}
if (Test-HbxProtectedPath $file) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $file -Message "Executable or protected system file blocked from quarantine: $file" }
New-Item -ItemType Directory -Force -Path $qRoot | Out-Null
$sha = (Get-HbxSha256 -Path $file)
$dest = Join-Path $qRoot ("{0}_{1}" -f $in.transactionId, [IO.Path]::GetFileName($file))
Move-Item -LiteralPath $file -Destination $dest -ErrorAction Stop
$ok = (Test-Path -LiteralPath $dest) -and !(Test-Path -LiteralPath $file) -and ((Get-HbxSha256 -Path $dest) -eq $sha)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $file -Before $file -After $dest -Verified $ok -RollbackAvailable $true -RollbackToken "$dest|$file|$sha" -Message "Moved to verified SHA-256 quarantine."
