$ErrorActionPreference = 'Stop'

function Find-NsisDirectory {
    $command = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($command) { return Split-Path -Parent $command.Source }
    foreach ($root in @(${env:ProgramFiles(x86)}, $env:ProgramFiles)) {
        if (-not $root) { continue }
        $directory = Join-Path $root 'NSIS'
        if (Test-Path -LiteralPath (Join-Path $directory 'makensis.exe')) { return $directory }
    }
    return $null
}

$directory = Find-NsisDirectory
if (-not $directory) {
    $choco = Get-Command choco.exe -ErrorAction Stop
    & $choco.Source install nsis --yes --no-progress
    if ($LASTEXITCODE -ne 0) { throw "NSIS installation failed with exit code $LASTEXITCODE." }
    $directory = Find-NsisDirectory
}
if (-not $directory) { throw 'NSIS makensis.exe was not found after installation.' }
if ($env:GITHUB_PATH) {
    Add-Content -LiteralPath $env:GITHUB_PATH -Value $directory -Encoding utf8
}
$env:PATH = "$directory;$env:PATH"
& (Join-Path $directory 'makensis.exe') /VERSION
if ($LASTEXITCODE -ne 0) { throw "NSIS version check failed with exit code $LASTEXITCODE." }
