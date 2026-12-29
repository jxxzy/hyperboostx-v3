param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dataDir = Get-HbxParam $in 'DataDir' $in.target
if ([string]::IsNullOrWhiteSpace($dataDir) -or !(Test-Path -LiteralPath $dataDir -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dataDir -Message 'DataDir not found.' }
$stale = @(Get-ChildItem -LiteralPath $dataDir -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'hbx-script-in-*.json' -or ($_.Extension -eq '.tmp' -and $_.Length -eq 0) })
$removed = 0; foreach ($f in $stale) { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue; $removed++ }
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dataDir -Before "$($stale.Count) stale" -After "$removed cleaned" -Verified $true -RollbackAvailable $false -Message "Cleaned $removed stale temp/lock item(s)."
