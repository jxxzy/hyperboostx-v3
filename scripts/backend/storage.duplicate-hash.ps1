param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$folder = Get-HbxParam $in 'FolderPath' $in.target
if ([string]::IsNullOrWhiteSpace($folder) -or !(Test-Path -LiteralPath $folder -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'Folder not found.' }
if (Test-HbxProtectedPath $folder) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'System/protected folder blocked.' }
$groups = @(Get-ChildItem -LiteralPath $folder -File -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.Length -gt 0 -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } | Group-Object Length | Where-Object { $_.Count -gt 1 } | ForEach-Object {
    $_.Group | ForEach-Object { $h = (Get-HbxSha256 -Path $_.FullName); [pscustomobject]@{ path = $_.FullName; sha = $h; size = $_.Length } }
} | Group-Object sha | Where-Object { $_.Count -gt 1 } | ForEach-Object {
    [ordered]@{ sha256 = $_.Name; count = $_.Count; paths = @($_.Group | Select-Object -ExpandProperty path) }
})
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Before 'Read-only hash' -After "$($groups.Count) duplicate group(s)" -Verified $true -RollbackAvailable $false -Message "Found $($groups.Count) SHA-256 duplicate group(s)." -Data $groups
