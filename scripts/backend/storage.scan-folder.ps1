param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$folder = Get-HbxParam $in 'FolderPath' $in.target
if ([string]::IsNullOrWhiteSpace($folder) -or !(Test-Path -LiteralPath $folder -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'Folder not found.' }
if (Test-HbxProtectedPath $folder) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Message 'System/protected folder blocked.' }
$files = @(Get-ChildItem -LiteralPath $folder -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1000)
$totalBytes = ($files | Measure-Object -Property Length -Sum).Sum
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $folder -Before 'Read-only' -After "$($files.Count) files ($totalBytes bytes)" -Verified $true -RollbackAvailable $false -Message "Scanned $($files.Count) files cleanly." -Data @{ fileCount = $files.Count; totalBytes = $totalBytes }
