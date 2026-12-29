param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$pkgName = (Get-HbxParam $in 'PackageName' $in.target).Trim()
if ([string]::IsNullOrWhiteSpace($pkgName)) { Write-HbxResult -Success $false -ExitCode 10 -ActionId $in.actionId -TransactionId $in.transactionId -Target $pkgName -Message 'PackageName is required.' }
$prot = Test-HbxProtectedApp $pkgName
$running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $pkgName.ToLowerInvariant().Contains($_.ProcessName.ToLowerInvariant()) } | Select-Object -ExpandProperty ProcessName -Unique)
$allowed = (-not $prot) -and ($running.Count -eq 0)
Write-HbxResult -Success $true -ExitCode ($(if ($prot) {70} else {0})) -ActionId $in.actionId -TransactionId $in.transactionId -Target $pkgName -Before "Protected=$prot" -After "Allowed=$allowed" -Verified $true -RollbackAvailable $false -Message ($(if ($prot) {"Protected application blocked by safety policy: $pkgName"} elseif ($running.Count -gt 0) {"Running process detected ($($running -join ',')); close app first."} else {"Non-essential candidate ready for explicit confirmation."}))
