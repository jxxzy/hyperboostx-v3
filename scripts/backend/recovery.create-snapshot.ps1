param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$outPath = Get-HbxParam $in 'OutputPath' $in.target
if ([string]::IsNullOrWhiteSpace($outPath) -or (Test-HbxProtectedPath $outPath)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $outPath -Message 'Invalid or protected OutputPath.' }
$snap = [ordered]@{
    schemaVersion = 1; createdUtc = (Get-Date).ToUniversalTime().ToString('o')
    powerScheme = ((& "$env:SystemRoot\System32\powercfg.exe" /getactivescheme 2>&1 | Out-String).Trim())
    startupCount = @((Get-ItemProperty 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }).Count
}
$parent = Split-Path $outPath -Parent; if ($parent -and !(Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
($snap | ConvertTo-Json -Depth 4) | Set-Content -LiteralPath $outPath -Encoding UTF8
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $outPath -Before 'None' -After 'Saved' -Verified $true -RollbackAvailable $true -Message "Recovery snapshot written to $outPath"
