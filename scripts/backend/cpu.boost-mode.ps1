param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$mode = (Get-HbxParam $in 'Mode' 'inspect').ToLowerInvariant()
$boost = Get-HbxParam $in 'BoostMode' ''
$qBoost = (& "$env:SystemRoot\System32\powercfg.exe" /q SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE 2>&1 | Out-String)
$beforeHex = ([regex]::Match($qBoost, 'Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)')).Groups[1].Value
if ($mode -eq 'inspect') {
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'PERFBOOSTMODE' -Before "0x$beforeHex" -After "0x$beforeHex" -Verified $true -RollbackAvailable $false -Message 'Read current PERFBOOSTMODE AC/DC policy.' -Data @{ query = $qBoost }
}
if ($boost -notin @('0','1','2','3','4')) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $boost -Message 'BoostMode must be 0..4.' }
& "$env:SystemRoot\System32\powercfg.exe" /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE $boost
& "$env:SystemRoot\System32\powercfg.exe" /setactive SCHEME_CURRENT
$qAfter = (& "$env:SystemRoot\System32\powercfg.exe" /q SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE 2>&1 | Out-String)
$afterHex = ([regex]::Match($qAfter, 'Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)')).Groups[1].Value
$ok = ([Convert]::ToInt32($afterHex, 16) -eq [int]$boost)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target "PERFBOOSTMODE=$boost" -Before "0x$beforeHex" -After "0x$afterHex" -Verified $ok -RollbackAvailable $true -RollbackToken $beforeHex -Message "Set PERFBOOSTMODE=$boost (verified 0x$afterHex)."
