param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$onlyProb = (Get-HbxParam $in 'OnlyProblems' 'false').ToLowerInvariant() -eq 'true'
$devs = @(Get-CimInstance Win32_PnPEntity -ErrorAction Stop | Where-Object { -not $onlyProb -or $_.ConfigManagerErrorCode -ne 0 } | Select-Object -First 200 Name,PNPClass,Status,ConfigManagerErrorCode,Manufacturer)
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'Win32_PnPEntity' -Before 'Read-only' -After "$($devs.Count) devices" -Verified $true -RollbackAvailable $false -Message "Enumerated $($devs.Count) PnP devices." -Data $devs
