param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dataDir = Get-HbxParam $in 'DataDir' $in.target
if ([string]::IsNullOrWhiteSpace($dataDir) -or !(Test-Path -LiteralPath $dataDir -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dataDir -Message 'DataDir not found.' }
$db = Join-Path $dataDir 'hyperboostx.db'
if (!(Test-Path -LiteralPath $db -PathType Leaf)) { Write-HbxResult -Success $false -ExitCode 20 -ActionId $in.actionId -TransactionId $in.transactionId -Target $db -Message 'hyperboostx.db not found.' }
$bak = Join-Path $dataDir ("hyperboostx.script-backup-{0}.db" -f $in.transactionId)
Copy-Item -LiteralPath $db -Destination $bak -Force
$sha1 = (Get-HbxSha256 -Path $db); $sha2 = (Get-HbxSha256 -Path $bak)
$ok = ($sha1 -eq $sha2)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $bak -Before $sha1 -After $sha2 -Verified $ok -RollbackAvailable $true -RollbackToken $bak -Message "Backed up database with matching SHA-256."
