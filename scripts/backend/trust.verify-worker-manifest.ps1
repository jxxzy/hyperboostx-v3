param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$dir = Get-HbxParam $in 'InstallDir' $in.target
if ([string]::IsNullOrWhiteSpace($dir) -or !(Test-Path -LiteralPath $dir -PathType Container)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dir -Message 'InstallDir not found.' }
$worker = Join-Path $dir 'HyperBoostX.Worker.exe'
$manifest = Join-Path $dir 'worker-manifest.json'
if (!(Test-Path -LiteralPath $worker) -or !(Test-Path -LiteralPath $manifest)) { Write-HbxResult -Success $false -ExitCode 80 -ActionId $in.actionId -TransactionId $in.transactionId -Target $dir -Message 'HyperBoostX.Worker.exe or worker-manifest.json missing.' }
$m = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
$actual = (Get-HbxSha256 -Path $worker)
$ok = $actual.Equals([string]$m.workerSha256, [StringComparison]::OrdinalIgnoreCase)
Write-HbxResult -Success $ok -ExitCode ($(if ($ok) {0} else {80})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $worker -Before ([string]$m.workerSha256) -After $actual -Verified $ok -RollbackAvailable $false -Message ($(if ($ok) {'worker-manifest.json matches HyperBoostX.Worker.exe SHA-256.'} else {'worker-manifest.json SHA-256 mismatch!'}))
