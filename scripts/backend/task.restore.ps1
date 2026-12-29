param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$tp = Get-HbxParam $in 'TaskPath' $in.target
$xmlPath = Get-HbxParam $in 'XmlPath' ''
if ([string]::IsNullOrWhiteSpace($tp) -or -not $tp.StartsWith('\') -or [string]::IsNullOrWhiteSpace($xmlPath) -or !(Test-Path -LiteralPath $xmlPath)) {
    Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'Invalid TaskPath or XmlPath.'
}
if (Test-HbxProtectedTask $tp) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message "Protected task blocked: $tp" }
if (!(Test-HbxElevated)) { Write-HbxResult -Success $false -ExitCode 30 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'Administrator elevation required.' }
$xmlContent = Get-Content -LiteralPath $xmlPath -Raw -Encoding UTF8
$idx = $tp.LastIndexOf('\'); $folderPath = if ($idx -eq 0) {'\'} else {$tp.Substring(0,$idx)}; $name = $tp.Substring($idx+1)
$svc = New-Object -ComObject 'Schedule.Service'; $svc.Connect()
$folder = $svc.GetFolder($folderPath)
$prevXml = ''
try { $prevXml = [string]$folder.GetTask($name).Xml } catch { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'Target task not found.' }
$null = $folder.RegisterTask($name, $xmlContent, 6, $null, $null, 0)
$nowXml = [string]$folder.GetTask($name).Xml
$ok = ($nowXml.Length -gt 0)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Before "Xml($($prevXml.Length) chars)" -After "Xml($($nowXml.Length) chars)" -Verified $ok -RollbackAvailable $true -Message "Restored task XML for $tp."
