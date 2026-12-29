param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dataDir = Get-HbxParam $in 'DataDir' ''
$bakPath = Get-HbxParam $in 'BackupPath' ''
if ([string]::IsNullOrWhiteSpace($dataDir) -or [string]::IsNullOrWhiteSpace($bakPath) -or !(Test-Path -LiteralPath $bakPath -PathType Leaf)) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $bakPath -Message 'DataDir or BackupPath not found.'
}
$bytes = [IO.File]::ReadAllBytes($bakPath)
if ($bytes.Length -lt 16 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 15) -ne 'SQLite format 3') {
    Write-HbxResult -Success $false -ExitCode 60 -ActionId $in.actionId -TransactionId $in.transactionId -Target $bakPath -Message 'Backup file is not a valid SQLite 3 database.'
}
$db = Join-Path $dataDir 'hyperboostx.db'
$preBak = Join-Path $dataDir ("hyperboostx.pre-restore-{0}.db" -f $in.transactionId)
if (Test-Path -LiteralPath $db) { Copy-Item -LiteralPath $db -Destination $preBak -Force }
Copy-Item -LiteralPath $bakPath -Destination $db -Force
$ok = ((Get-HbxSha256 -Path $db) -eq (Get-HbxSha256 -Path $bakPath))
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {60})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $db -Before $preBak -After $bakPath -Verified $ok -RollbackAvailable $true -RollbackToken $preBak -Message 'Restored SQLite database with pre-restore backup.'
