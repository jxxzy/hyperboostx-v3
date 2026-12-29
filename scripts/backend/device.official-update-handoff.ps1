param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$vendor = (Get-HbxParam $in 'Vendor' 'Windows').Trim().ToLowerInvariant()
$url = switch ($vendor) {
    'nvidia' { 'https://www.nvidia.com/Download/index.aspx' }
    'amd'    { 'https://www.amd.com/en/support' }
    'intel'  { 'https://www.intel.com/content/www/us/en/download-center/home.html' }
    default  { 'ms-settings:windowsupdate-optionalupdates' }
}
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $vendor -Before 'Handoff URL' -After $url -Verified $true -RollbackAvailable $false -Message "Official vendor driver handoff: $url" -Data @{ url = $url }
