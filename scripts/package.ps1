param(
    [switch]$SkipTests,
    [switch]$SkipPortableSmoke,
    [switch]$RunInstallerSmoke,
    [switch]$RequireSigned,
    [string]$CertificateThumbprint = '',
    [string]$TimestampServer = 'https://timestamp.digicert.com'
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
 $testStatus='SKIPPED'
 if(-not $SkipTests){
  & dotnet test HyperBoostX.sln -c Release --nologo --logger 'trx;LogFileName=core.trx' --results-directory artifacts/test-results
  if($LASTEXITCODE -ne 0){throw 'Tests failed.'}
  $testStatus='PASS'
 }

 Write-Output 'Running NuGet vulnerability audit...'
 $vulnOutput=& dotnet list HyperBoostX.sln package --vulnerable --include-transitive 2>&1
 if($LASTEXITCODE -ne 0){throw 'NuGet vulnerability audit command failed.'}
 $vulnLines=@($vulnOutput | Where-Object { $_ -match '^\s*>\s+\S' })
 if($vulnLines.Count -gt 0){
  $vulnLines | ForEach-Object { Write-Error $_ }
  throw "Vulnerable NuGet package(s) detected: $($vulnLines.Count)"
 }
 $nugetAuditStatus='PASS (0 vulnerable packages)'

 Write-Output 'Generating CycloneDX 1.5 SBOM...'
 & python scripts/generate_sbom.py
 if($LASTEXITCODE -ne 0){throw 'SBOM generation failed.'}
 $sbomPath=Join-Path $root 'dist/SBOM.cdx.json'
 if(!(Test-Path -LiteralPath $sbomPath)){throw 'dist/SBOM.cdx.json was not generated.'}

 $publish=Join-Path $root 'artifacts/publish/win-x64'
 # Preserve the previous payload and always publish into an empty directory.
 # A reused publish tree can silently ship stale DLLs and nested license folders.
 if(Test-Path -LiteralPath $publish){
  $resolved=[IO.Path]::GetFullPath($publish)
  $expected=[IO.Path]::GetFullPath((Join-Path $root 'artifacts/publish/win-x64'))
  $archive=[IO.Path]::GetFullPath((Join-Path $root ('artifacts/publish/previous-'+[Guid]::NewGuid().ToString('N'))))
  $allowed=[IO.Path]::GetFullPath((Join-Path $root 'artifacts/publish'))+[IO.Path]::DirectorySeparatorChar
  if($resolved -ne $expected -or !$archive.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase) -or ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe publish directory.'}
  Move-Item -LiteralPath $resolved -Destination $archive
 }

 & dotnet publish src/HyperBoostX.App/HyperBoostX.App.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o $publish
 if($LASTEXITCODE -ne 0){throw 'Desktop publish failed.'}
 & dotnet publish src/HyperBoostX.Cli/HyperBoostX.Cli.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o $publish
 if($LASTEXITCODE -ne 0){throw 'CLI publish failed.'}
 & dotnet publish src/HyperBoostX.Worker/HyperBoostX.Worker.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o $publish
 if($LASTEXITCODE -ne 0){throw 'Privileged worker publish failed.'}
 if(!(Test-Path -LiteralPath (Join-Path $publish 'HyperBoostX.Worker.exe'))){throw 'Published worker executable is missing.'}

 $signingCert = $null
 $signtoolExe = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
 if(-not $signtoolExe){
  $signtoolExe = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
 }
 $ownedBinaries=@('HyperBoostX.exe','HyperBoostX.dll','HyperBoostX.Core.dll','HyperBoostX.Windows.dll','HyperBoostX.Worker.exe','HyperBoostX.Worker.dll','hbx.exe','hbx.dll')
 if(-not [string]::IsNullOrWhiteSpace($CertificateThumbprint)){
  if(-not $TimestampServer.StartsWith('https://',[StringComparison]::OrdinalIgnoreCase)){throw "TimestampServer must use HTTPS (received '$TimestampServer')."}
  $cleanThumb = ($CertificateThumbprint -replace '\s','').ToUpperInvariant()
  $signingCert = Get-ChildItem -Path Cert:\CurrentUser\My,Cert:\LocalMachine\My -CodeSigningCert -ErrorAction SilentlyContinue | Where-Object { $_.Thumbprint -eq $cleanThumb } | Select-Object -First 1
  if($null -eq $signingCert){throw "Code signing certificate with thumbprint '$cleanThumb' not found in CurrentUser\\My or LocalMachine\\My."}
  if($signingCert.Subject -eq $signingCert.Issuer){throw "Self-signed certificate '$($signingCert.Subject)' is refused for production signing (BLK-SIGN-001 requires a trusted CA certificate)."}
  foreach($binName in $ownedBinaries){
   $binPath = Join-Path $publish $binName
   if(!(Test-Path -LiteralPath $binPath)){continue}
   if($signtoolExe){
    & $signtoolExe sign /fd SHA256 /tr $TimestampServer /td SHA256 /sha1 $cleanThumb $binPath | Out-Null
    if($LASTEXITCODE -ne 0){throw "signtool sign failed for $binName (exit $LASTEXITCODE)"}
    & $signtoolExe verify /pa /all /v $binPath | Out-Null
    if($LASTEXITCODE -ne 0){throw "signtool verify failed for $binName (exit $LASTEXITCODE)"}
   } else {
    $res = Set-AuthenticodeSignature -LiteralPath $binPath -Certificate $signingCert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
    if($res.Status -ne 'Valid' -or $null -eq $res.TimeStamperCertificate){throw "Authenticode signing/timestamping failed for $binName ($($res.Status)): $($res.StatusMessage)"}
   }
  }
 }
 $workerHash = (Get-FileHash -LiteralPath (Join-Path $publish 'HyperBoostX.Worker.exe') -Algorithm SHA256).Hash
 [ordered]@{
  schemaVersion = 1
  workerFile = 'HyperBoostX.Worker.exe'
  workerSha256 = $workerHash
  generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
 } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $publish 'worker-manifest.json') -Encoding UTF8

 $rootDocs=@('README.md','RELEASE_STATUS.md','PRIVACY.md','THIRD_PARTY_NOTICES.md','CHANGELOG.md')
 Copy-Item -LiteralPath $rootDocs -Destination $publish

 $publishDocs=Join-Path $publish 'docs'
 New-Item -ItemType Directory -Force -Path $publishDocs | Out-Null
 $docFiles=@(
  'docs/AUDIT_FIX_2026-11-16.md',
  'docs/INSTALL_GUIDE.md',
  'docs/TROUBLESHOOTING.md',
  'docs/SECURITY_THREAT_MODEL.md',
  'docs/EXTERNAL_TOOLS.md',
  'docs/LICENSE_MATRIX.md',
  'docs/SOURCE_PROVENANCE.md',
  'docs/THIRD_PARTY_MODIFICATIONS.md',
  'docs/FINAL_ACCEPTANCE.md',
  'docs/FEATURE_CONTRACTS.md',
  'docs/FEATURE_ACCEPTANCE_MATRIX.md',
  'docs/SAFETY_CONTRACT.md',
  'docs/EMBEDDED_FEATURE_AUDIT.md',
  'docs/EMBEDDED_INTEGRATION_MATRIX.md',
  'docs/TOOL_CAPABILITY_COVERAGE.md',
  'docs/ICON_BRANDING.md',
  'docs/SECURITY_MODEL.md',
  'docs/RELEASE_BLOCKER_MATRIX.md',
  'docs/FEATURE_COMPLETENESS_BACKLOG.md',
  'docs/FEATURE_MATURITY_MATRIX.md',
  'docs/ROUTE_BEHAVIOR_MATRIX.md',
  'docs/READ_ONLY_ROUTE_REMEDIATION_MATRIX.md',
  'docs/WORKFLOW_ACTION_COVERAGE.md',
  'docs/SCRIPT_BACKEND_SECURITY.md',
  'docs/SCRIPT_FEATURE_MATRIX.md',
  'docs/LIMITED_SUBFEATURE_CLOSURE.md',
  'docs/FINAL_STABLE_EXECUTION_PLAN.md',
  'docs/FINAL_STABLE_CHECKLIST.md',
  'docs/FINAL_STABLE_CHANGELOG.md',
  'docs/TRACEABILITY_DISPOSITION_LEDGER.md'
 )
 Copy-Item -LiteralPath $docFiles -Destination $publishDocs
 $publishRegistry=Join-Path $publishDocs 'registry'
 New-Item -ItemType Directory -Force -Path $publishRegistry | Out-Null
 Get-ChildItem -LiteralPath (Join-Path $root 'docs\registry') -Filter '*.json' -File | Copy-Item -Destination $publishRegistry -Force
 $publishBackend=Join-Path $publish 'scripts\backend'
 New-Item -ItemType Directory -Force -Path $publishBackend | Out-Null
 Get-ChildItem -LiteralPath (Join-Path $root 'scripts\backend') -Filter '*.ps1' -File | Copy-Item -Destination $publishBackend -Force
 if(!(Test-Path -LiteralPath (Join-Path $publishBackend '_common.ps1')) -or !(Test-Path -LiteralPath (Join-Path $publishRegistry 'script-backend-manifest.json'))){throw 'Failed to copy script backend or manifest into publish directory.'}
 Copy-Item -LiteralPath $sbomPath -Destination (Join-Path $publishDocs 'SBOM.cdx.json')
 Copy-Item -LiteralPath packaging/licenses -Destination $publish -Recurse -Force
 $publishAssets=Join-Path $publish 'Assets'
 New-Item -ItemType Directory -Force -Path $publishAssets | Out-Null
 Copy-Item -LiteralPath src/HyperBoostX.App/Assets/HyperBoostX.ico -Destination (Join-Path $publishAssets 'HyperBoostX.ico') -Force
 Copy-Item -LiteralPath src/HyperBoostX.App/Assets/Brand -Destination $publishAssets -Recurse -Force

 $files=Get-ChildItem -LiteralPath $publish -File -Recurse
 $install=@();$uninstall=@();$directories=@()
 foreach($file in $files){
  $relative=$file.FullName.Substring($publish.Length+1)
  $parent=Split-Path $relative -Parent
  $install += 'SetOutPath "$INSTDIR'+ $(if($parent){'\'+$parent}else{''})+'"'
  $install += 'File "'+$file.FullName+'"'
  $uninstall += 'Delete "$INSTDIR\'+$relative+'"'
  if($parent){$directories += $parent}
 }
 foreach($dir in @($directories | Sort-Object -Unique | Sort-Object Length -Descending)){$uninstall += 'RMDir "$INSTDIR\'+$dir+'"'}
 $install | Set-Content -LiteralPath packaging/payload-install.nsh -Encoding UTF8
 $uninstall | Set-Content -LiteralPath packaging/payload-uninstall.nsh -Encoding UTF8

 New-Item -ItemType Directory -Force -Path dist | Out-Null
 $makensis=$null
 $cmd=Get-Command makensis.exe -ErrorAction SilentlyContinue
 if($cmd){$makensis=$cmd.Source}
 if(-not $makensis){
  $makensis=@('C:\Program Files (x86)\NSIS\makensis.exe','C:\Program Files\NSIS\makensis.exe') | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
 }
 if(-not $makensis){throw 'NSIS makensis.exe was not found in PATH or standard Program Files locations.'}
 $nsisArgs = @('/WX', '/V2')
 if($null -ne $signingCert){ $nsisArgs += '/DSIGNED_RELEASE' }
 $nsisArgs += 'packaging/installer.nsi'
 & $makensis @nsisArgs
 if($LASTEXITCODE -ne 0){throw 'Installer compile failed.'}

 $setupPath=Join-Path $root 'dist/HyperBoostX-v3-Setup-x64.exe'
 if($null -ne $signingCert){
  if($signtoolExe){
   & $signtoolExe sign /fd SHA256 /tr $TimestampServer /td SHA256 /sha1 $cleanThumb $setupPath | Out-Null
   if($LASTEXITCODE -ne 0){throw "signtool sign failed for Setup (exit $LASTEXITCODE)"}
   & $signtoolExe verify /pa /all /v $setupPath | Out-Null
   if($LASTEXITCODE -ne 0){throw "signtool verify failed for Setup (exit $LASTEXITCODE)"}
  } else {
   $setupRes = Set-AuthenticodeSignature -LiteralPath $setupPath -Certificate $signingCert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
   if($setupRes.Status -ne 'Valid' -or $null -eq $setupRes.TimeStamperCertificate){throw "Authenticode signing/timestamping failed for Setup ($($setupRes.Status)): $($setupRes.StatusMessage)"}
  }
  $evSignDir = Join-Path $root 'evidence\BLK-SIGN-001'
  New-Item -ItemType Directory -Force -Path $evSignDir | Out-Null
  "signtool sign /fd SHA256 /tr $TimestampServer /td SHA256 /sha1 <REDACTED_THUMBPRINT> <owned-binaries-and-setup>" | Set-Content -LiteralPath (Join-Path $evSignDir 'signing-command.txt') -Encoding UTF8
  $allSignTargets = @($ownedBinaries | ForEach-Object { Join-Path $publish $_ } | Where-Object { Test-Path -LiteralPath $_ }) + @($setupPath)
  ($allSignTargets | ForEach-Object { Get-AuthenticodeSignature -LiteralPath $_ | Format-List Path,Status,StatusMessage,SignerCertificate,TimeStamperCertificate | Out-String }) -join "`n" | Set-Content -LiteralPath (Join-Path $evSignDir 'signature-report.txt') -Encoding UTF8
  $chain = New-Object System.Security.Cryptography.X509Certificates.X509Chain
  $null = $chain.Build($signingCert)
  ($chain.ChainElements | ForEach-Object { "Subject=$($_.Certificate.Subject) | Issuer=$($_.Certificate.Issuer) | NotAfter=$($_.Certificate.NotAfter.ToUniversalTime().ToString('O'))" }) | Set-Content -LiteralPath (Join-Path $evSignDir 'certificate-chain.txt') -Encoding UTF8
  $reqOut = & (Join-Path $publish 'hbx.exe') verify-signed $publish --require-signed 2>&1
  $reqRc = $LASTEXITCODE
  "ExitCode=$reqRc`n$($reqOut -join "`n")" | Set-Content -LiteralPath (Join-Path $evSignDir 'require-signed-result.txt') -Encoding UTF8
  if($reqRc -ne 0){throw "hbx verify-signed --require-signed failed with exit $reqRc"}
  (Get-FileHash -LiteralPath $allSignTargets -Algorithm SHA256 | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" }) | Set-Content -LiteralPath (Join-Path $evSignDir 'checksums.txt') -Encoding ASCII
 }
 if($RequireSigned){
  $reqTargets = @($ownedBinaries | ForEach-Object { Join-Path $publish $_ } | Where-Object { Test-Path -LiteralPath $_ }) + @($setupPath)
  foreach($reqBin in $reqTargets){
   $chk = Get-AuthenticodeSignature -LiteralPath $reqBin
   if($chk.Status -ne 'Valid' -or $null -eq $chk.TimeStamperCertificate){
    throw "Release signing gate FAILED (-RequireSigned): '$reqBin' status=$($chk.Status), timestamped=$($null -ne $chk.TimeStamperCertificate)."
   }
  }
  & (Join-Path $publish 'hbx.exe') verify-signed $publish --require-signed | Out-Null
  if($LASTEXITCODE -ne 0){throw "Release signing gate FAILED (-RequireSigned): hbx.exe verify-signed returned $LASTEXITCODE."}
 }
 $portablePath=Join-Path $root 'dist/HyperBoostX-v3-Portable-x64.zip'
 $portableStage=Join-Path ([IO.Path]::GetTempPath()) ('HyperBoostX-portable-stage-'+[Guid]::NewGuid().ToString('N'))
 try {
  New-Item -ItemType Directory -Force -Path $portableStage | Out-Null
  Copy-Item -Path ($publish+'\*') -Destination $portableStage -Recurse -Force
  "HyperBoostX V3 Portable Mode`nData is isolated inside .\PortableData\ beside the executable.`n" | Set-Content -LiteralPath (Join-Path $portableStage 'portable.mode') -Encoding UTF8
  Compress-Archive -Path ($portableStage+'\*') -DestinationPath $portablePath -Force
 } finally {
  if(Test-Path -LiteralPath $portableStage){Remove-Item -LiteralPath $portableStage -Recurse -Force -ErrorAction SilentlyContinue}
 }

 $hashTargets=@($setupPath,$portablePath,$sbomPath)
 $hashes=Get-FileHash -LiteralPath $hashTargets -Algorithm SHA256
 $hashes | ForEach-Object {$_.Hash+'  '+(Split-Path $_.Path -Leaf)} | Set-Content -LiteralPath dist/SHA256SUMS.txt -Encoding ASCII

 # Authenticode verification (honest — never fabricated)
 $sigTargets=@(
  (Join-Path $publish 'HyperBoostX.exe'),
  (Join-Path $publish 'HyperBoostX.Worker.exe'),
  (Join-Path $publish 'hbx.exe'),
  $setupPath
 )
 $signatures=@()
 foreach($bin in $sigTargets){
  $sig=Get-AuthenticodeSignature -LiteralPath $bin
  $signatures += [ordered]@{
   file=(Split-Path $bin -Leaf)
   status=$sig.Status.ToString()
   signer=$(if($sig.SignerCertificate){$sig.SignerCertificate.Subject}else{$null})
   timestamper=$(if($sig.TimeStamperCertificate){$sig.TimeStamperCertificate.Subject}else{$null})
  }
 }

 # Automated portable ZIP smoke
 $portableSmokeStatus='SKIPPED'
 if(-not $SkipPortableSmoke){
  $smokeRoot=Join-Path ([IO.Path]::GetTempPath()) ('HyperBoostX-portable-smoke-'+[Guid]::NewGuid().ToString('N'))
  $smokeData=Join-Path $smokeRoot 'data'
  $smokeExtract=Join-Path $smokeRoot 'app'
  try {
   Expand-Archive -LiteralPath $portablePath -DestinationPath $smokeExtract -Force
   $requiredInZip=@(
    'HyperBoostX.exe','HyperBoostX.Worker.exe','hbx.exe','worker-manifest.json','portable.mode',
    'scripts\backend\_common.ps1','docs\registry\script-backend-manifest.json',
    'docs\SBOM.cdx.json','docs\EXTERNAL_TOOLS.md','docs\LICENSE_MATRIX.md',
    'docs\SOURCE_PROVENANCE.md','docs\THIRD_PARTY_MODIFICATIONS.md','docs\FINAL_ACCEPTANCE.md',
    'docs\SCRIPT_BACKEND_SECURITY.md','docs\READ_ONLY_ROUTE_REMEDIATION_MATRIX.md','docs\WORKFLOW_ACTION_COVERAGE.md',
    'docs\SCRIPT_FEATURE_MATRIX.md','docs\LIMITED_SUBFEATURE_CLOSURE.md',
    'docs\registry\script-feature-matrix.json','docs\registry\limited-subfeature-closure.json'
   )
   foreach($rel in $requiredInZip){
    if(!(Test-Path -LiteralPath (Join-Path $smokeExtract $rel))){throw "Portable archive missing required file: $rel"}
   }
   & (Join-Path $smokeExtract 'hbx.exe') self-check | Out-Null
   if($LASTEXITCODE -ne 0){throw 'Portable CLI self-check failed.'}
   if(!(Test-Path -LiteralPath (Join-Path $smokeExtract 'PortableData\hyperboostx.db'))){throw 'Portable mode did not create isolated PortableData\hyperboostx.db inside extracted folder.'}
   $portableSmokeStatus='PASS'
  } finally {
   if(Test-Path -LiteralPath $smokeRoot){Remove-Item -LiteralPath $smokeRoot -Recurse -Force -ErrorAction SilentlyContinue}
  }
 }

 # Optional installer smoke (clean environment only)
 $installerSmokeStatus='NOT_RUN'
 if($RunInstallerSmoke){
  if((Test-Path 'HKLM:\Software\HyperBoostX-v3') -or (Test-Path 'HKCU:\Software\HyperBoostX-v3')){
   $installerSmokeStatus='SKIPPED_EXISTING_INSTALL'
   Write-Warning 'Skipping installer smoke because HyperBoostX-v3 is already registered on this host (HKLM/HKCU).'
  } else {
   & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'installer-smoke.ps1')
   if($LASTEXITCODE -ne 0){throw 'Installer smoke failed.'}
   $installerSmokeStatus='PASS'
  }
 }

 # Honest Stable Gate evaluation (never bypassed or fabricated)
 $stableGateStatus='FAIL'
 $stableGateDetail=''
 $gateOut=& python scripts/validate_stable_gate.py 2>&1
 if($LASTEXITCODE -eq 0){
  $stableGateStatus='PASS'
  $stableGateDetail=($gateOut -join "`n").Trim()
 } else {
  $stableGateStatus='FAIL'
  $stableGateDetail=(($gateOut | Select-Object -First 3) -join ' | ').Trim()
 }

 $gitCommit=(& git rev-parse HEAD 2>$null | Select-Object -First 1)
 $sbomObj=Get-Content -LiteralPath $sbomPath -Raw | ConvertFrom-Json
 # Package creation precedes strict UI/UAT qualification of these exact bytes.
 # The packaging stage must never self-certify FINAL STABLE.
 $verdict='DEVELOPMENT INCOMPLETE'

 $artifactEntries=@()
 foreach($h in $hashes){
  $fi=Get-Item -LiteralPath $h.Path
  $leaf=Split-Path $h.Path -Leaf
  $sigMatch=$signatures | Where-Object { $_.file -eq $leaf } | Select-Object -First 1
  $artifactEntries += [ordered]@{
   name=$leaf
   bytes=$fi.Length
   sha256=$h.Hash
   authenticode=$(if($sigMatch){$sigMatch.status}else{'N/A'})
  }
 }

 $manifest=[ordered]@{
  schemaVersion=1
  product='HyperBoostX V3'
  version='3.0.0'
  generatedAtUtc=[DateTimeOffset]::UtcNow.ToString('O')
  gitCommit=$gitCommit
  payloadSha256=[ordered]@{
   'HyperBoostX.exe'=(Get-FileHash -LiteralPath (Join-Path $publish 'HyperBoostX.exe') -Algorithm SHA256).Hash
   'hbx.exe'=(Get-FileHash -LiteralPath (Join-Path $publish 'hbx.exe') -Algorithm SHA256).Hash
   'HyperBoostX.Worker.exe'=(Get-FileHash -LiteralPath (Join-Path $publish 'HyperBoostX.Worker.exe') -Algorithm SHA256).Hash
  }
  targetFramework='net10.0-windows'
  verdict=$verdict
  gates=[ordered]@{
   tests=$testStatus
   nugetVulnerabilityAudit=$nugetAuditStatus
   portableSmoke=$portableSmokeStatus
   installerSmoke=$installerSmokeStatus
   stableGate=$stableGateStatus
   stableGateSummary=$stableGateDetail
  }
  sbom=[ordered]@{
   file='SBOM.cdx.json'
   components=$sbomObj.components.Count
   sha256=($hashes | Where-Object { (Split-Path $_.Path -Leaf) -eq 'SBOM.cdx.json' } | Select-Object -First 1).Hash
  }
  signatures=$signatures
  artifacts=$artifactEntries
 }
 $manifestPath=Join-Path $root 'dist/release-manifest.json'
 ($manifest | ConvertTo-Json -Depth 6) | Set-Content -LiteralPath $manifestPath -Encoding UTF8

 Write-Output "Release pipeline completed: installer, portable archive, SBOM, SHA256SUMS.txt, and release-manifest.json created in dist. Verdict: $verdict"
} finally {Pop-Location}
