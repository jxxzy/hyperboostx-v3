param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$max = 200
$rawMax = Get-HbxParam $in 'MaxLines' '200'
if ($rawMax -match '^\d+$') { $max = [Math]::Min([Math]::Max([int]$rawMax, 10), 1000) }
$cbsPath = Join-Path $env:SystemRoot 'Logs\CBS\CBS.log'
if (!(Test-Path -LiteralPath $cbsPath)) { Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $cbsPath -Before 'Absent' -After 'Absent' -Verified $true -RollbackAvailable $false -Message 'CBS.log not present.' }
try {
    $tail = @(Get-Content -LiteralPath $cbsPath -Tail $max -ErrorAction Stop | Where-Object { $_ -match ', (Error|Warning|CSI|SFC)' } | Select-Object -Last 60)
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $cbsPath -Before "Tail $max" -After "$($tail.Count) matching lines" -Verified $true -RollbackAvailable $false -Message "Parsed $($tail.Count) CBS servicing lines." -Data $tail
} catch {
    Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $cbsPath -Message "Cannot read CBS.log: $($_.Exception.Message)"
}
