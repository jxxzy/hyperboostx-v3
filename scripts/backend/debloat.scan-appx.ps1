param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$q = (Get-HbxParam $in 'Query' '').Trim().ToLowerInvariant()
$pkgs = @(Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { [string]::IsNullOrWhiteSpace($q) -or $_.Name.ToLowerInvariant().Contains($q) } | Select-Object -First 200 | ForEach-Object {
    [ordered]@{ name = $_.Name; packageFullName = $_.PackageFullName; publisher = $_.Publisher; version = [string]$_.Version; nonRemovable = [bool]$_.NonRemovable; protected = ([bool]$_.NonRemovable -or (Test-HbxProtectedApp $_.Name)) }
})
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'AppxInventory' -Before 'Read-only' -After "$($pkgs.Count) packages" -Verified $true -RollbackAvailable $false -Message "Enumerated $($pkgs.Count) Appx/MSIX packages." -Data $pkgs
