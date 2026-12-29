param([Parameter(Mandatory = $true)][string]$InputJsonFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$in = Read-HbxInputJson -InputJsonFile $InputJsonFile

$filter = (Get-HbxParam $in 'FilterState' 'All').Trim().ToLowerInvariant()
$query = (Get-HbxParam $in 'Query' '').Trim().ToLowerInvariant()
try {
    $rows = Get-CimInstance -ClassName Win32_Service -ErrorAction Stop | ForEach-Object {
        $protected = Test-HbxProtectedService $_.Name
        $sv = Get-Service -Name $_.Name -ErrorAction SilentlyContinue
        $deps = @(); if ($sv) { $deps = @($sv.ServicesDependedOn | Select-Object -ExpandProperty Name) }
        $dependents = @(); if ($sv) { $dependents = @($sv.DependentServices | Select-Object -ExpandProperty Name) }
        [ordered]@{
            name = $_.Name; displayName = $_.DisplayName; state = $_.State; startMode = $_.StartMode
            protected = $protected; dependencies = ($deps -join ', '); dependentServices = ($dependents -join ', ')
        }
    } | Where-Object {
        ($filter -eq 'all' -or ($filter -eq 'auto' -and $_.startMode -eq 'Auto') -or ($_.state.ToLowerInvariant() -eq $filter)) -and
        ([string]::IsNullOrWhiteSpace($query) -or $_.name.ToLowerInvariant().Contains($query) -or $_.displayName.ToLowerInvariant().Contains($query))
    } | Select-Object -First 250
    $list = @($rows)
    Write-HbxResult -Success $true -ExitCode 0 -ActionId $in.actionId -TransactionId $in.transactionId -Target $in.target -Before "$($list.Count) services" -After "$($list.Count) services" -Verified $true -RollbackAvailable $false -Message "Enumerated $($list.Count) services." -Data $list
} catch {
    Write-HbxResult -Success $false -ExitCode 20 -ActionId $in.actionId -TransactionId $in.transactionId -Target $in.target -Message "Service query unavailable: $($_.Exception.Message)"
}
