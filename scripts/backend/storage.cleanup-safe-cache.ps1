param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$folder = Get-HbxParam $in 'TargetFolder' ''
$qRoot = Get-HbxParam $in 'QuarantineRoot' ''
$apply = (Get-HbxParam $in 'Apply' 'false').ToLowerInvariant() -eq 'true'
if ([string]::IsNullOrWhiteSpace($folder) -or !(Test-Path -LiteralPath $folder -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'TargetFolder not found.' }
if (Test-HbxProtectedPath $folder) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'System/protected folder blocked.' }
$candidates = @(Get-ChildItem -LiteralPath $folder -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in @('.tmp','.cache','.log') -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
if (-not $apply) {
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Before 'Preview' -After "$($candidates.Count) safe candidate(s)" -Verified $true -RollbackAvailable $false -Message "Found $($candidates.Count) safe cache candidate(s)."
}
if ([string]::IsNullOrWhiteSpace($qRoot)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'QuarantineRoot required when Apply=true.' }
New-Item -ItemType Directory -Force -Path $qRoot | Out-Null
$moved = 0
foreach ($c in $candidates) {
    Move-Item -LiteralPath $c.FullName -Destination (Join-Path $qRoot ("{0}_{1}" -f $in.transactionId, $c.Name)) -ErrorAction Stop
    $moved++
}
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Before "$($candidates.Count) active" -After "$moved quarantined" -Verified $true -RollbackAvailable $true -Message "Quarantined $moved safe temp/cache file(s)."
