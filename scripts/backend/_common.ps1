# HyperBoostX V3 Shared Secure Script Backend Helpers (PowerShell 5.1 Compatible)
# Exit Codes:
#   0  = Success
#   10 = InvalidInput
#   20 = Unsupported
#   30 = PermissionRequired
#   40 = Timeout
#   50 = VerificationFailed
#   60 = RollbackFailed
#   70 = ProtectedTarget
#   80 = ScriptIntegrityFailed
#   90 = UnauthorizedAction

Set-StrictMode -Version Latest

function Read-HbxInputJson {
    param([Parameter(Mandatory = $true)][string]$InputJsonFile)
    if ([string]::IsNullOrWhiteSpace($InputJsonFile) -or !(Test-Path -LiteralPath $InputJsonFile)) {
        Write-HbxResult -Success $false -ExitCode 10 -ActionId 'unknown' -TransactionId 'unknown' -Target '' -Before '' -After '' -Verified $false -RollbackAvailable $false -Message 'Input JSON file missing.'
    }
    $raw = Get-Content -LiteralPath $InputJsonFile -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) {
        Write-HbxResult -Success $false -ExitCode 10 -ActionId 'unknown' -TransactionId 'unknown' -Target '' -Before '' -After '' -Verified $false -RollbackAvailable $false -Message 'Input JSON file empty.'
    }
    return ($raw | ConvertFrom-Json)
}

function Write-HbxResult {
    param(
        [bool]$Success,
        [int]$ExitCode,
        [string]$ActionId = '',
        [string]$TransactionId = '',
        [string]$Target = '',
        [string]$Before = '',
        [string]$After = '',
        [bool]$Verified = $false,
        [bool]$RollbackAvailable = $false,
        [string]$RollbackToken = '',
        [string]$Message = '',
        $Data = $null
    )
    $obj = [ordered]@{
        success           = $Success
        exitCode          = $ExitCode
        actionId          = $ActionId
        transactionId     = $TransactionId
        target            = $Target
        before            = $Before
        after             = $After
        verified          = $Verified
        rollbackAvailable = $RollbackAvailable
        rollbackToken     = $RollbackToken
        message           = $Message
        data              = $Data
    }
    $json = $obj | ConvertTo-Json -Depth 6 -Compress
    [Console]::Out.WriteLine($json)
    exit $ExitCode
}

function Get-HbxParam {
    param($InputObj, [string]$Name, [string]$Default = '')
    if ($null -eq $InputObj -or $null -eq $InputObj.parameters) { return $Default }
    $prop = $InputObj.parameters.PSObject.Properties[$Name]
    if ($null -eq $prop -or $null -eq $prop.Value) { return $Default }
    return [string]$prop.Value
}

function Get-HbxSha256 {
    param([Parameter(Mandatory = $true)][string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $bytes = $sha.ComputeHash($fs)
        return ([BitConverter]::ToString($bytes) -replace '-', '').ToUpperInvariant()
    } finally {
        $fs.Dispose()
        $sha.Dispose()
    }
}

function Test-HbxElevated {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $pr = New-Object Security.Principal.WindowsPrincipal($id)
    return $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-HbxProtectedService {
    param([string]$ServiceName)
    $n = ($ServiceName + '').Trim().ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($n)) { return $true }
    $protectedNames = @(
        'windefend','sense','wdnissvc','mpssvc','bfe','dhcp','dnscache','nlasvc','netprofm','nsi',
        'rpcss','dcomlaunch','lsm','samss','eventlog','plugplay','wscsvc','securityhealthservice',
        'wininit','cryptsvc','trustedinstaller','wuauserv','usosvc','bits','vss','schedule','power',
        'audiosrv','audioendpointbuilder','nvdisplay.containerlocalsystem','amdfendrsr','igccservice',
        'vgc','vgk','easyanticheat','easyanticheat_eos','beservice','faceit','icue','fancontrolservice',
        'msiserver','brokerinfrastructure','coremessagingregistrar','staterepository'
    )
    if ($protectedNames -contains $n) { return $true }
    if ($n -match 'defender|security|firewall|anticheat|vanguard|battleye|nvidia|amd|intel|realtek|audio|fan|pump|cooler') { return $true }
    return $false
}

function Test-HbxProtectedTask {
    param([string]$TaskPath)
    $p = ($TaskPath + '').Trim().ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($p) -or -not $p.StartsWith('\')) { return $true }
    if ($p.StartsWith('\microsoft\windows\windows defender') -or
        $p.StartsWith('\microsoft\windows\defender') -or
        $p.StartsWith('\microsoft\windows\windowsupdate') -or
        $p.StartsWith('\microsoft\windows\updateorchestrator') -or
        $p.StartsWith('\microsoft\windows\systemrestore') -or
        $p.StartsWith('\microsoft\windows\chkdsk') -or
        $p.StartsWith('\microsoft\windows\bitlocker') -or
        $p.StartsWith('\microsoft\windows\security') -or
        $p.StartsWith('\microsoft\windows\servicing') -or
        $p.StartsWith('\microsoft\windows\wininit')) { return $true }
    return $false
}

function Test-HbxProtectedApp {
    param([string]$Name)
    $n = ($Name + '').Trim().ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($n)) { return $true }
    $tokens = @(
        'microsoft.windowsstore','microsoft.sechealthui','microsoft.windows.shellexperiencehost',
        'microsoft.windows.startmenuexperiencehost','microsoft.desktopappinstaller','microsoft.vclibs',
        'microsoft.ui.xaml','microsoft.net','edgewebview2','defender','windows security',
        'visual c++','directx','vulkan','nvidia','amd','radeon','intel','realtek',
        'vanguard','battleye','easyanticheat','faceit','hyperboostx','audio','driver','wifi','bluetooth'
    )
    foreach ($t in $tokens) {
        if ($n.Contains($t)) { return $true }
    }
    return $false
}

function Test-HbxProtectedPath {
    param([string]$CandidatePath)
    if ([string]::IsNullOrWhiteSpace($CandidatePath)) { return $true }
    $ext = [IO.Path]::GetExtension($CandidatePath).ToLowerInvariant()
    if ($ext -in @('.exe','.dll','.sys','.msi','.msix','.appx','.bat','.cmd','.ps1','.psm1','.reg','.cat','.inf')) { return $true }
    try {
        $full = [IO.Path]::GetFullPath($CandidatePath)
        $blockedRoots = @(
            $env:SystemRoot,
            ${env:ProgramFiles},
            ${env:ProgramFiles(x86)},
            $env:ProgramData
        ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
        foreach ($r in $blockedRoots) {
            $normR = [IO.Path]::GetFullPath($r).TrimEnd('\') + '\'
            if ($full.StartsWith($normR, [StringComparison]::OrdinalIgnoreCase) -or $full.Equals($normR.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
                return $true
            }
        }
        if (Test-Path -LiteralPath $full) {
            $attrs = (Get-Item -LiteralPath $full -Force).Attributes
            if ($attrs -band [IO.FileAttributes]::ReparsePoint) { return $true }
        }
    } catch { return $true }
    return $false
}
