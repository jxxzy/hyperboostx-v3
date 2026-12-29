param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dataDir = Get-HbxParam $in 'DataDir' $in.target
if ([string]::IsNullOrWhiteSpace($dataDir) -or !(Test-Path -LiteralPath $dataDir -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dataDir -Message 'DataDir not found.' }
$db = Join-Path $dataDir 'hyperboostx.db'
$bak = Join-Path $dataDir 'hyperboostx.backup.db'
$dbExists = Test-Path -LiteralPath $db -PathType Leaf
$validHdr = $false
if ($dbExists) {
    $bytes = [IO.File]::ReadAllBytes($db)
    if ($bytes.Length -ge 16 -and [Text.Encoding]::ASCII.GetString($bytes, 0, 15) -eq 'SQLite format 3') { $validHdr = $true }
}
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $db -Before "Exists=$dbExists" -After "HeaderOk=$validHdr BackupExists=$(Test-Path -LiteralPath $bak)" -Verified $true -RollbackAvailable $false -Message "SQLite header=$validHdr, backup=$(Test-Path -LiteralPath $bak)"
