param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$mode = (Get-HbxParam $in 'Mode' 'inspect').ToLowerInvariant()
$planGuid = (Get-HbxParam $in 'PlanGuid' '').Trim()
$activeOut = (& "$env:SystemRoot\System32\powercfg.exe" /getactivescheme 2>&1 | Out-String).Trim()
if ($mode -eq 'inspect') {
    $list = & "$env:SystemRoot\System32\powercfg.exe" /list 2>&1 | Out-String
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'powercfg' -Before $activeOut -After $activeOut -Verified $true -RollbackAvailable $false -Message 'Enumerated active and installed power plans.' -Data @{ active = $activeOut; plans = $list }
}
if ($planGuid -notmatch '^[0-9a-fA-F]{8}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{12}$') {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $planGuid -Message 'Invalid PlanGuid.'
}
$prevMatch = [regex]::Match($activeOut, '([0-9a-fA-F]{8}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{4}\-[0-9a-fA-F]{12})')
$prevGuid = if ($prevMatch.Success) { $prevMatch.Groups[1].Value } else { '' }
& "$env:SystemRoot\System32\powercfg.exe" /setactive $planGuid 2>&1 | Out-Null
$afterOut = (& "$env:SystemRoot\System32\powercfg.exe" /getactivescheme 2>&1 | Out-String).Trim()
$ok = $afterOut.ToLowerInvariant().Contains($planGuid.ToLowerInvariant())
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $planGuid -Before $prevGuid -After $planGuid -Verified $ok -RollbackAvailable $true -RollbackToken $prevGuid -Message "Active power plan verified: $afterOut"
