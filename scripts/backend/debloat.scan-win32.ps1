param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$q = (Get-HbxParam $in 'Query' '').Trim().ToLowerInvariant()
$paths = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*','HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*')
$apps = @(Get-ItemProperty -Path $paths -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -and ([string]::IsNullOrWhiteSpace($q) -or $_.DisplayName.ToLowerInvariant().Contains($q)) } | Select-Object -First 200 DisplayName,Publisher,DisplayVersion,InstallDate | ForEach-Object {
    [ordered]@{ name = $_.DisplayName; publisher = [string]$_.Publisher; version = [string]$_.DisplayVersion; installDate = [string]$_.InstallDate; protected = (Test-HbxProtectedApp "$($_.DisplayName) $($_.Publisher)") }
})
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'Win32Inventory' -Before 'Read-only' -After "$($apps.Count) apps" -Verified $true -RollbackAvailable $false -Message "Enumerated $($apps.Count) Win32 apps (uninstall strings never executed arbitrarily)." -Data $apps
