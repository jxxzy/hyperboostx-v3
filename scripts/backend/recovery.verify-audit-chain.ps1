param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dataDir = Get-HbxParam $in 'DataDir' $in.target
if ([string]::IsNullOrWhiteSpace($dataDir) -or !(Test-Path -LiteralPath $dataDir -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dataDir -Message 'DataDir not found.' }
$evDir = Join-Path $dataDir 'evidence\transactions'
$count = 0; $invalid = 0
if (Test-Path -LiteralPath $evDir) {
    foreach ($f in (Get-ChildItem -LiteralPath $evDir -Filter '*.json' -File -ErrorAction SilentlyContinue)) {
        $count++
        try { $null = (Get-Content -LiteralPath $f.FullName -Raw | ConvertFrom-Json) } catch { $invalid++ }
    }
}
$ok = ($invalid -eq 0)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {50})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $evDir -Before "$count files" -After "invalid=$invalid" -Verified $ok -RollbackAvailable $false -Message "Verified $count transaction evidence file(s); invalid=$invalid."
