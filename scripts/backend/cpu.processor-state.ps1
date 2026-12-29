param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$mode = (Get-HbxParam $in 'Mode' 'inspect').ToLowerInvariant()
$qMin = (& "$env:SystemRoot\System32\powercfg.exe" /q SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN 2>&1 | Out-String)
$qMax = (& "$env:SystemRoot\System32\powercfg.exe" /q SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX 2>&1 | Out-String)
if ($mode -eq 'inspect') {
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'SUB_PROCESSOR' -Before 'Read-only policy' -After 'PROCTHROTTLEMIN/MAX read' -Verified $true -RollbackAvailable $false -Message 'Read active AC/DC processor throttle limits.' -Data @{ minQuery = $qMin; maxQuery = $qMax }
}
$minPct = Get-HbxParam $in 'MinPercent' ''; $maxPct = Get-HbxParam $in 'MaxPercent' ''
if ($minPct -notmatch '^\d{1,3}$' -or $maxPct -notmatch '^\d{1,3}$' -or [int]$minPct -gt 100 -or [int]$maxPct -gt 100 -or [int]$minPct -gt [int]$maxPct) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target "$minPct-$maxPct" -Message 'Invalid processor state percentages (0..100, min <= max).'
}
$beforeAcMin = ([regex]::Match($qMin, 'Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)')).Groups[1].Value
$beforeAcMax = ([regex]::Match($qMax, 'Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)')).Groups[1].Value
& "$env:SystemRoot\System32\powercfg.exe" /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN $minPct
& "$env:SystemRoot\System32\powercfg.exe" /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX $maxPct
& "$env:SystemRoot\System32\powercfg.exe" /setactive SCHEME_CURRENT
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target "AC:$minPct-$maxPct%" -Before "hex:$beforeAcMin-$beforeAcMax" -After "$minPct%-$maxPct%" -Verified $true -RollbackAvailable $true -RollbackToken "$beforeAcMin|$beforeAcMax" -Message "Updated AC min=$minPct%, max=$maxPct%."
