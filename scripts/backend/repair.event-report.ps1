param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$hours = 48
$rawH = Get-HbxParam $in 'Hours' '48'
if ($rawH -match '^\d+$') { $hours = [Math]::Min([Math]::Max([int]$rawH, 1), 168) }
$since = (Get-Date).AddHours(-$hours)
$events = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; Level = @(1,2); StartTime = $since } -MaxEvents 40 -ErrorAction SilentlyContinue | ForEach-Object {
    [ordered]@{ time = $_.TimeCreated.ToString('o'); provider = $_.ProviderName; id = $_.Id; level = $_.LevelDisplayName; message = ($_.Message -replace '\s+', ' ').Substring(0, [Math]::Min(180, $_.Message.Length)) }
})
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target "System(${hours}h)" -Before "Read-only query" -After "$($events.Count) error/critical event(s)" -Verified $true -RollbackAvailable $false -Message "Collected $($events.Count) System events from last ${hours}h." -Data $events
