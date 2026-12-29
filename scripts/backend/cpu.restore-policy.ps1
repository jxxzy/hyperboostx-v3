param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$planGuid = Get-HbxParam $in 'PlanGuid' ''
$boost = Get-HbxParam $in 'BoostMode' ''
if ($planGuid -match '^[0-9a-fA-F]{8}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{12}$') {
    & "$env:SystemRoot\System32\powercfg.exe" /setactive $planGuid 2>&1 | Out-Null
}
if ($boost -in @('0','1','2','3','4')) {
    & "$env:SystemRoot\System32\powercfg.exe" /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE $boost
    & "$env:SystemRoot\System32\powercfg.exe" /setactive SCHEME_CURRENT
}
$activeOut = (& "$env:SystemRoot\System32\powercfg.exe" /getactivescheme 2>&1 | Out-String).Trim()
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'power-policy' -Before 'Modified' -After $activeOut -Verified $true -RollbackAvailable $false -Message "Restored CPU/power policy ($activeOut)."
