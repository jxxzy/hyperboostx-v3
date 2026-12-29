param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$tp = Get-HbxParam $in 'TaskPath' $in.target
$outPath = Get-HbxParam $in 'OutputPath' ''
if ([string]::IsNullOrWhiteSpace($tp) -or -not $tp.StartsWith('\') -or $tp.Contains('..')) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message 'Invalid task path.' }
if (Test-HbxProtectedTask $tp) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Message "Protected task export blocked: $tp" }
$idx = $tp.LastIndexOf('\'); $folderPath = if ($idx -eq 0) {'\'} else {$tp.Substring(0,$idx)}; $name = $tp.Substring($idx+1)
$svc = New-Object -ComObject 'Schedule.Service'; $svc.Connect()
$t = $svc.GetFolder($folderPath).GetTask($name)
$xml = [string]$t.Xml
if (-not [string]::IsNullOrWhiteSpace($outPath)) {
    if (Test-HbxProtectedPath $outPath) { Write-HbxResult -Success $false -ExitCode 70 -ActionId $in.actionId -TransactionId $in.transactionId -Target $outPath -Message 'OutputPath in protected location blocked.' }
    $parent = Split-Path $outPath -Parent; if ($parent -and !(Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
    Set-Content -LiteralPath $outPath -Value $xml -Encoding UTF8
}
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $tp -Before "Task XML" -After "Exported ($($xml.Length) chars)" -Verified $true -RollbackAvailable $false -Message "Exported XML for $tp." -Data @{ length = $xml.Length; outputPath = $outPath }
