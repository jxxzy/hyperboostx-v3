param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$ifs = @(Get-NetIPInterface -AddressFamily IPv4 -ErrorAction SilentlyContinue | Select-Object InterfaceAlias,NlMtu,ConnectionState)
$routes = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Select-Object InterfaceAlias,NextHop,RouteMetric)
Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target 'IPv4-MTU' -Before 'Read-only' -After "$($ifs.Count) interfaces" -Verified $true -RollbackAvailable $false -Message "Inspected $($ifs.Count) MTU entries and $($routes.Count) default routes." -Data @{ interfaces = $ifs; routes = $routes }
