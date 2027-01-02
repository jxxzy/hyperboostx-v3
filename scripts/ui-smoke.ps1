param([switch]$AllowUnavailableCapabilities,[string]$Executable,[string]$DataDirectory,[string]$OutputDirectory,[string]$NavigationCatalog=(Join-Path $PSScriptRoot '..\src\HyperBoostX.App\Assets\navigation.json'),[string]$ActionCoverageOutput=(Join-Path $PSScriptRoot '..\docs\registry\ui-action-coverage.json'),[string]$RollbackCoveragePath=(Join-Path $PSScriptRoot '..\docs\registry\action-rollback-coverage.json'),[switch]$NavigationOnly)
$ErrorActionPreference='Stop'
trap {
 $failure=$_
 if($smokeChild -and !$smokeChild.HasExited){Stop-Process -Id $smokeChild.Id -Force -ErrorAction SilentlyContinue}
 if($other -and !$other.HasExited){Stop-Process -Id $other.Id -Force}
 if($second -and !$second.HasExited){Stop-Process -Id $second.Id -Force}
 if($p -and !$p.HasExited){Stop-Process -Id $p.Id -Force}
 Write-Error -ErrorRecord $failure -ErrorAction Continue
 throw $failure
}
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class HbxDialogNative { [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint command); [DllImport("user32.dll", SetLastError=true)] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags); }'
$repoRoot=Split-Path -Parent $PSScriptRoot
$releaseManifestFile=Join-Path $repoRoot 'dist\release-manifest.json'
$sourceCommit=(& git -C $repoRoot rev-parse HEAD 2>$null | Select-Object -First 1)
$exeSha256=(Get-FileHash -LiteralPath $Executable -Algorithm SHA256).Hash
$releaseManifestSha256=$null
if(Test-Path -LiteralPath $releaseManifestFile){
 $releaseManifest=Get-Content -LiteralPath $releaseManifestFile -Raw | ConvertFrom-Json
 $releaseManifestSha256=(Get-FileHash -LiteralPath $releaseManifestFile -Algorithm SHA256).Hash
}
if(-not $NavigationOnly -and -not $AllowUnavailableCapabilities){
 if(-not $releaseManifest){throw 'Strict UI smoke requires a freshly generated release manifest.'}
 if($releaseManifest.gitCommit -ne $sourceCommit -or $releaseManifest.payloadSha256.'HyperBoostX.exe' -ne $exeSha256){
  throw 'Strict UI smoke executable/commit does not match the packaged release candidate.'
 }
}
$strictEvidenceRoot=$null
if(-not $NavigationOnly -and -not $AllowUnavailableCapabilities){
 $strictEvidenceRoot=Join-Path $repoRoot ('evidence\release-candidate\'+$releaseManifestSha256+'\ui')
 New-Item -ItemType Directory -Force -Path $strictEvidenceRoot | Out-Null
 Remove-Item -Path (Join-Path $strictEvidenceRoot '*.json') -Force -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
New-Item -ItemType Directory -Force -Path $DataDirectory | Out-Null
# Seed isolated smoke fixtures inside $DataDirectory (zero host %TEMP% or Startup folder mutation)
$isoTempDir=Join-Path $DataDirectory 'IsolatedTemp'
$isoStartupDir=Join-Path $DataDirectory 'IsolatedStartup'
New-Item -ItemType Directory -Force -Path $isoTempDir,$isoStartupDir | Out-Null
$isoOldTmp=Join-Path $isoTempDir 'hbx-smoke-old.tmp'
[IO.File]::WriteAllText($isoOldTmp,'hbx isolated old temp fixture')
[IO.File]::SetLastWriteTimeUtc($isoOldTmp,[DateTime]::UtcNow.AddDays(-10))
[IO.File]::WriteAllText((Join-Path $isoStartupDir 'hbx-smoke-startup.txt'),'hbx isolated startup fixture')
$dupPayload=New-Object byte[] 2048
for($di=0;$di -lt $dupPayload.Length;$di++){$dupPayload[$di]=[byte](($di*37+13) -band 255)}
[IO.File]::WriteAllBytes((Join-Path $DataDirectory 'smoke-duplicate-a.txt'),$dupPayload)
[IO.File]::WriteAllBytes((Join-Path $DataDirectory 'smoke-duplicate-b.txt'),$dupPayload)
$hbxCliSrc=Join-Path (Split-Path -Parent $Executable) 'hbx.exe'
if(Test-Path -LiteralPath $hbxCliSrc){Copy-Item -LiteralPath $hbxCliSrc -Destination (Join-Path $DataDirectory 'smoke-gpu-target.exe') -Force}
$pwshExe=(Get-Command pwsh.exe -ErrorAction Stop).Source
$smokeChild=Start-Process -FilePath $pwshExe -ArgumentList @('-NoProfile','-Command','Start-Sleep -Seconds 600') -WindowStyle Hidden -PassThru
$rbLedger=Get-Content -LiteralPath $RollbackCoveragePath -Raw | ConvertFrom-Json
$actionableMap=@{}
foreach($ar in $rbLedger.routes){$actionableMap[$ar.RouteName]=$ar}
$routeActionChecks=@()
$allRouteWorkflowChecks=@()
$prototypeUxChecks=@()
function Wait-RouteWorkflowStatus([string]$Regex,[int]$TimeoutSec=35){
 $wfCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'RouteWorkflowStatus')
 $prevCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'PrimaryPreviewButton')
 $deadline=[DateTime]::UtcNow.AddSeconds($TimeoutSec)
 $last=''
 while([DateTime]::UtcNow -lt $deadline){
  $wfEl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$wfCond)
  $prevEl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$prevCond)
  if($wfEl){$last=$wfEl.Current.Name}
  if($last -cmatch '^Rollback=RollbackFailed'){throw "Route rollback failed: $last"}
  if($prevEl -and $prevEl.Current.IsEnabled -and $last -cmatch '^Error:'){throw "RouteWorkflowStatus reported error while waiting for '$Regex': $last"}
  if($prevEl -and $prevEl.Current.IsEnabled -and $last -cmatch $Regex){return $last}
  Start-Sleep -Milliseconds 120
 }
 throw "RouteWorkflowStatus did not match '$Regex' within ${TimeoutSec}s. Last='$last'"
}
function Save-WindowScreenshot([string]$Path){
 [HbxDialogNative]::SetForegroundWindow([IntPtr]$window.Current.NativeWindowHandle) | Out-Null
 Start-Sleep -Milliseconds 150
 $bounds=$window.Current.BoundingRectangle
 $bitmap=New-Object System.Drawing.Bitmap([int]$bounds.Width,[int]$bounds.Height)
 $graphics=[System.Drawing.Graphics]::FromImage($bitmap)
 try{
  # Capture the window directly to avoid screen-coordinate and DPI mismatches
  # in non-interactive hosted Windows sessions.
  $hdc=$graphics.GetHdc()
  try{$captured=[HbxDialogNative]::PrintWindow([IntPtr]$window.Current.NativeWindowHandle,$hdc,2)}
  finally{$graphics.ReleaseHdc($hdc)}
  if(!$captured){$graphics.CopyFromScreen([int]$bounds.X,[int]$bounds.Y,0,0,$bitmap.Size)}
  $bitmap.Save($Path)
 }
 finally{$graphics.Dispose();$bitmap.Dispose()}
}
function Invoke-ControlById([string]$AutomationId){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $deadline=[DateTime]::UtcNow.AddSeconds(30)
 $control=$null;$pattern=$null
 while([DateTime]::UtcNow -lt $deadline){
  $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
  if($control -and $control.Current.IsEnabled -and $control.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$pattern)){
   $pattern.Invoke();return
  }
  Start-Sleep -Milliseconds 100
 }
 throw "Control is not enabled or invokable: $AutomationId"
}
function Get-GridRowCount([string]$AutomationId){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $grid=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $pattern=$null
 if(!$grid -or !$grid.TryGetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern,[ref]$pattern)){return 0}
 return $pattern.Current.RowCount
}
function Set-ValueById([string]$AutomationId,[string]$Value){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition);$pattern=$null
 if(!$control -or !$control.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$pattern)){throw "Control value is unavailable: $AutomationId"}
 $pattern.SetValue($Value)
}
function Select-FirstGridRow([System.Windows.Automation.AutomationElement]$Grid){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::DataItem)
 $rows=$Grid.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition)
 foreach($row in $rows){
  $selection=$null
  if($row.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){$selection.Select();return $true}
 }
 return $false
}
function Select-ComboOptionById([string]$AutomationId,[string]$OptionName){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $expand=$null
 if(!$control -or !$control.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern,[ref]$expand)){throw "Combo box is not expandable: $AutomationId"}
 try{$control.SetFocus()}catch{}
 $expand.Expand()
 $optionCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$OptionName)
 $selection=$null
 $deadline=[DateTime]::UtcNow.AddSeconds(5)
 while([DateTime]::UtcNow -lt $deadline){
  Start-Sleep -Milliseconds 120
  $options=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$optionCondition)
  foreach($option in $options){if($option.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){break}}
  if($selection){break}
  if($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded){$expand.Expand()}
 }
 if(!$selection){
  $rootMatches=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.AndCondition($pidCondition,$optionCondition)))
  foreach($option in $rootMatches){if($option.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){break}}
 }
 if(!$selection){throw "Combo option is not selectable: $OptionName"}
 $selection.Select()
 $expand.Collapse()
 Start-Sleep -Milliseconds 250
}
function Get-SelectedComboOptionById([string]$AutomationId){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $selection=$null
 if(!$control -or !$control.TryGetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern,[ref]$selection)){throw "Combo selection is unavailable: $AutomationId"}
 $selected=$selection.Current.GetSelection()
 if($selected.Count -ne 1){throw "Combo has no unique selected option: $AutomationId"}
 return $selected[0].Current.Name
}
function Get-SettingsFileDialog([string]$AutomationId){
 $deadline=[DateTime]::UtcNow.AddSeconds(10)
 $dialog=$null
 $windowCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)
 while([DateTime]::UtcNow -lt $deadline){
  $dialogs=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$windowCondition)
  foreach($candidate in $dialogs){
   if($candidate.Current.Name -match '(?i)(export|import|ekspor|impor).*(settings|pengaturan|frametime)'){
    $dialog=$candidate;break
   }
  }
  if($dialog){break};Start-Sleep -Milliseconds 100
 }
 if(!$dialog -or $dialog.Current.NativeWindowHandle -eq 0){throw "Settings file dialog did not open: $AutomationId"}
 return $dialog
}
function Set-SettingsFileDialogPath([string]$AutomationId,[string]$Path){
 Invoke-ControlById $AutomationId
 $dialog=Get-SettingsFileDialog $AutomationId
 $dialogHandle=[IntPtr]$dialog.Current.NativeWindowHandle
 [HbxDialogNative]::SetForegroundWindow($dialogHandle) | Out-Null
 Start-Sleep -Milliseconds 150
 $fileNameCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'1148')
 $windowCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)
 $buttonCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)
 $closeDeadline=[DateTime]::UtcNow.AddSeconds(5)
 $attempt=0
 while([DateTime]::UtcNow -lt $closeDeadline){
  $attempt++
  $stillOpen=$false
  foreach($cand in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$windowCondition)){
   if([IntPtr]$cand.Current.NativeWindowHandle -eq $dialogHandle){$stillOpen=$true;$dialog=$cand;break}
  }
  if(-not $stillOpen){return}
  if($attempt -eq 1 -or $attempt -eq 3){
   [HbxDialogNative]::SetForegroundWindow($dialogHandle) | Out-Null
   Start-Sleep -Milliseconds 100
   $fileName=$dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$fileNameCondition)
   $value=$null
   if($fileName -and $fileName.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$value)){
    $value.SetValue($Path)
    $buttons=$dialog.FindAll([System.Windows.Automation.TreeScope]::Descendants,$buttonCondition)
    $invoked=$false
    foreach($button in $buttons){
     if($button.Current.AutomationId -ne '1' -and $button.Current.Name -notmatch '^(?i:open|buka|save|simpan)$'){continue}
     $invoke=$null
     if($button.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){
      $invoke.Invoke();$invoked=$true;break
     }
    }
    if(-not $invoked){
     [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    }
   }else{
    [System.Windows.Forms.SendKeys]::SendWait('%n')
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    [System.Windows.Forms.SendKeys]::SendWait($Path)
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
   }
  }elseif($attempt -eq 5){
   [HbxDialogNative]::SetForegroundWindow($dialogHandle) | Out-Null
   [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
  }
  Start-Sleep -Milliseconds 400
 }
 foreach($cand in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$windowCondition)){
  if([IntPtr]$cand.Current.NativeWindowHandle -eq $dialogHandle){
   throw "File dialog did not close after accepting path '$Path' for $AutomationId."
  }
 }
}
function Cancel-SettingsFileDialog([string]$AutomationId){
 Invoke-ControlById $AutomationId
 $dialog=Get-SettingsFileDialog $AutomationId
 [HbxDialogNative]::SetForegroundWindow([IntPtr]$dialog.Current.NativeWindowHandle) | Out-Null
 Start-Sleep -Milliseconds 150
 $buttonCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)
 $buttons=$dialog.FindAll([System.Windows.Automation.TreeScope]::Descendants,$buttonCondition)
 foreach($button in $buttons){
  if($button.Current.AutomationId -ne '2' -and $button.Current.Name -notmatch '^(?i:cancel|batal)$'){continue}
  $invoke=$null
  if($button.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){
   $invoke.Invoke()
   Start-Sleep -Milliseconds 300
   return
  }
 }
 [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
 Start-Sleep -Milliseconds 300
}
function Invoke-SettingsConfirmation([bool]$Accept){
 $automationId=if($Accept){6}else{7}
 $mainHandle=[IntPtr]$window.Current.NativeWindowHandle
 $deadline=[DateTime]::UtcNow.AddSeconds(10)
 while([DateTime]::UtcNow -lt $deadline){
  # A WPF MessageBox is a separate top-level window. Prefer its actual UIA
  # button so the smoke test proves the intended decision, not just that a
  # WM_COMMAND happened to reach an owned popup.
  $dialogs=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidCondition)
  foreach($dialog in $dialogs){
   if($dialog.Current.NativeWindowHandle -eq 0 -or [IntPtr]$dialog.Current.NativeWindowHandle -eq $mainHandle){continue}
   $buttonCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)
   $buttons=$dialog.FindAll([System.Windows.Automation.TreeScope]::Descendants,$buttonCondition)
   foreach($button in $buttons){
    $matches=if($Accept){$button.Current.Name -match '^(?i:yes|ya)$'}else{$button.Current.Name -match '^(?i:no|tidak)$'}
    if(!$matches){continue}
    $invoke=$null
    if($button.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){
     $invoke.Invoke()
     Start-Sleep -Milliseconds 250
     return
    }
   }
  }
  # Native fallback for MessageBox implementations that do not expose their
  # buttons through UIA. GW_ENABLEDPOPUP is valid only after it differs from
  # the application window.
  $handle=[HbxDialogNative]::GetWindow($mainHandle,6)
  if($handle -ne [IntPtr]::Zero -and $handle -ne $mainHandle){
   [HbxDialogNative]::SendMessage($handle,0x0111,[IntPtr]$automationId,[IntPtr]::Zero) | Out-Null
   Start-Sleep -Milliseconds 250
   $remaining=[HbxDialogNative]::GetWindow($mainHandle,6)
   if($remaining -eq [IntPtr]::Zero -or $remaining -eq $mainHandle){return}
  }
  Start-Sleep -Milliseconds 100
 }
 throw "Settings confirmation dialog did not accept the requested decision: $Accept"
}
$p=Start-Process -FilePath $Executable -ArgumentList @('--data-dir',('"'+$DataDirectory+'"')) -PassThru
$root=[System.Windows.Automation.AutomationElement]::RootElement
$pidCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)
$deadline=[DateTime]::UtcNow.AddSeconds(30)
$window=$null
while([DateTime]::UtcNow -lt $deadline){
 $window=$root.FindFirst([System.Windows.Automation.TreeScope]::Children,$pidCondition)
 if($window){break};Start-Sleep -Milliseconds 300
}
if(!$window){throw 'App window did not appear.'}
# Accept local-only first-run notice, when present (may be a sibling top-level window).
$nameCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'OK')
$okDeadline=[DateTime]::UtcNow.AddSeconds(5)
$okDismissed=$false
while([DateTime]::UtcNow -lt $okDeadline -and !$okDismissed){
 $windows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidCondition)
 foreach($candidate in $windows){
  $okItems=$candidate.FindAll([System.Windows.Automation.TreeScope]::Descendants,$nameCondition)
  foreach($ok in $okItems){$invoke=$null;if($ok.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){$invoke.Invoke();$okDismissed=$true;break};if($ok.Current.NativeWindowHandle -ne 0){[HbxDialogNative]::SendMessage([IntPtr]$ok.Current.NativeWindowHandle,0xF5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null;$okDismissed=$true;break}}
  if($okDismissed){break}
 }
 if(!$okDismissed){Start-Sleep -Milliseconds 150}
}
Start-Sleep -Seconds 3
$windows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidCondition)
foreach($candidate in $windows){if($candidate.Current.AutomationId -eq 'HyperBoostXMain'){$window=$candidate}}
$statusCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'OperationStatus')
$status=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$statusCondition)
if(!$status){throw 'Main window status not found.'}
$routes=Get-Content -LiteralPath $NavigationCatalog -Raw | ConvertFrom-Json
if($routes.Count -ne 73){throw "Expected 73 reference routes, found $($routes.Count)."}
$results=@()
$actionResults=@()
function Record-UiActionResult([string]$Route,[string]$ActionId,[string]$ControlId,[string]$ExpectedSub,[string]$StatusText){
 $script:actionResults += [pscustomobject]@{
  route=$Route
  actionId=$ActionId
  controlId=$ControlId
  statusObserved=$StatusText
  verified=($StatusText -match $ExpectedSub)
 }
}
$settingsFlowEvidence=$null
$searchCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'SearchFeatures')
$search=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$searchCondition)
$fileAnalysisFixture=Join-Path $OutputDirectory 'file-analysis-fixture'
$frametimeFixture=Join-Path $OutputDirectory 'frametime-fixture.csv'
@('frametime_ms,cpu,gpu,disk_io,temperature')+@(1..100|ForEach-Object{if($_ -gt 95){'45,80,95,8,78'}else{'12,35,55,1,65'}})|Set-Content -LiteralPath $frametimeFixture -Encoding ASCII
New-Item -ItemType Directory -Force -Path $fileAnalysisFixture | Out-Null
$fileAnalysisBytes=New-Object byte[] (1024*1024)
$fileAnalysisRng=[System.Security.Cryptography.RandomNumberGenerator]::Create()
try{$fileAnalysisRng.GetBytes($fileAnalysisBytes)}finally{$fileAnalysisRng.Dispose()}
[IO.File]::WriteAllBytes((Join-Path $fileAnalysisFixture 'duplicate-a.bin'),$fileAnalysisBytes)
[IO.File]::WriteAllBytes((Join-Path $fileAnalysisFixture 'duplicate-b.bin'),$fileAnalysisBytes)
function Wait-AppIdle([int]$TimeoutSec=30){
 $idleDeadline=[DateTime]::UtcNow.AddSeconds($TimeoutSec)
 Start-Sleep -Milliseconds 120
 while([DateTime]::UtcNow -lt $idleDeadline){
  try{if($search.Current.IsEnabled){return}}catch{}
  Start-Sleep -Milliseconds 120
 }
}
function Select-RouteByName([string]$PageName){
 $searchReady=$false;$searchDeadline=[DateTime]::UtcNow.AddSeconds(60)
 while(!$searchReady -and [DateTime]::UtcNow -lt $searchDeadline){
  try{
   if($search.Current.IsEnabled){
    $search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($PageName)
    $searchReady=$true
   }else{Start-Sleep -Milliseconds 100}
  }catch [System.Windows.Automation.ElementNotEnabledException]{Start-Sleep -Milliseconds 100}
 }
 if(!$searchReady){throw "Navigation search remained disabled before route: $PageName"}
 $listItemCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)
 $nameCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$PageName)
 $condition=New-Object System.Windows.Automation.AndCondition($listItemCond,$nameCond)
 $selected=$false;$selectionDeadline=[DateTime]::UtcNow.AddSeconds(30)
 $lastReset=[DateTime]::UtcNow
 while(!$selected -and [DateTime]::UtcNow -lt $selectionDeadline){
  $vp=$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
  $curVal=$vp.Current.Value
  if($curVal -ne $PageName -or ([DateTime]::UtcNow - $lastReset).TotalSeconds -ge 2){
   try{
    if($search.Current.IsEnabled){
     $vp.SetValue('')
     Start-Sleep -Milliseconds 60
     $vp.SetValue($PageName)
     $lastReset=[DateTime]::UtcNow
    }
   }catch [System.Windows.Automation.ElementNotEnabledException]{}
  }
  $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition)
  foreach($item in $all){
   if($item.Current.AutomationId -notlike 'ui.*'){continue}
   $pattern=$null
   if($item.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern)){
    try{$pattern.Select();$selected=$true;break}catch [System.Windows.Automation.ElementNotEnabledException]{}
   }
  }
  if(!$selected){Start-Sleep -Milliseconds 120}
 }
 if(!$selected){
  $searchVal='';$searchEn=$false;$listCount=0;$opStatus=''
  try{$searchVal=$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value}catch{}
  try{$searchEn=$search.Current.IsEnabled}catch{}
  try{$listCount=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$listItemCond).Count}catch{}
  try{$opStatus=$status.Current.Name}catch{}
  throw "Navigation failed: $PageName (SearchValue='$searchVal', SearchEnabled=$searchEn, ListItemCount=$listCount, OperationStatus='$opStatus')"
 }
 $titleCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'CurrentPageTitle')
 $pageTitle=$null
 $titleDeadline=[DateTime]::UtcNow.AddSeconds(12)
 while([DateTime]::UtcNow -lt $titleDeadline){
  $pageTitle=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$titleCondition)
  if($pageTitle -and $pageTitle.Current.Name -eq $PageName){break}
  Start-Sleep -Milliseconds 80
 }
 if(!$pageTitle -or $pageTitle.Current.Name -ne $PageName){
  $seenTitle=if($pageTitle){$pageTitle.Current.Name}else{'<null>'}
  throw "Route selection did not load the expected page: $PageName (observed CurrentPageTitle='$seenTitle')"
 }
 return $true
}
foreach($route in $routes){
 $page=$route.name
 $selected=Select-RouteByName $page
 $results += [pscustomobject]@{Page=$page;Selected=$selected}
 if(!$selected){throw "Navigation failed: $page"}
 if($NavigationOnly){continue}
 if($actionableMap.ContainsKey($page)){
  $preSnapTxId=''
  $preBoostTxId=''
  $appHealthOrigThresh=$null
  $appHealthSeeded=$false
  try{
   if($page -eq 'Backup Snapshot Center'){
    if(-not (Select-RouteByName 'Dashboard')){throw 'Failed to navigate to Dashboard to capture pre-restore snapshot.'}
    Invoke-ControlById 'PrimaryPreviewButton'
    $null=Wait-RouteWorkflowStatus '^(?:PreviewReady:|PreviewVerified=True)' 35
    Invoke-ControlById 'PrimaryActionButton'
    $snapApply=Wait-RouteWorkflowStatus '^Verified:' 35
    $snapTxMatch=[regex]::Match($snapApply,'TxId=([^\s|;]+)')
    if(!$snapTxMatch.Success){throw "Pre-restore Dashboard snapshot did not emit TxId: $snapApply"}
    $preSnapTxId=$snapTxMatch.Groups[1].Value.Trim()
    if(-not (Select-RouteByName 'One Click Boost')){throw 'Failed to navigate to One Click Boost to perturb state before snapshot restore.'}
    Invoke-ControlById 'PrimaryPreviewButton'
    $null=Wait-RouteWorkflowStatus '^(?:PreviewReady:|PreviewVerified=True)' 35
    Invoke-ControlById 'PrimaryActionButton'
    $boostApply=Wait-RouteWorkflowStatus '^Verified:' 35
    $boostTxMatch=[regex]::Match($boostApply,'TxId=([^\s|;]+)')
    if(!$boostTxMatch.Success){throw "Pre-restore One Click Boost did not emit TxId: $boostApply"}
    $preBoostTxId=$boostTxMatch.Groups[1].Value.Trim()
    if(-not (Select-RouteByName 'Backup Snapshot Center')){throw 'Failed to return to Backup Snapshot Center.'}
   }
   if($page -eq 'Application Health'){
    $smokeDb=Join-Path $DataDirectory 'hyperboostx.db'
    $appHealthOrigThresh=(@'
import sqlite3, sys
conn = sqlite3.connect(sys.argv[1], timeout=10)
try:
    row = conn.execute("SELECT value FROM settings WHERE key='memory-guard-threshold'").fetchone()
    print("__ABSENT__" if row is None else row[0])
    conn.execute("INSERT OR REPLACE INTO settings(key, value) VALUES ('memory-guard-threshold', '999')")
    conn.commit()
finally:
    conn.close()
'@ | python - $smokeDb).Trim()
    if($LASTEXITCODE -ne 0){throw 'Failed to seed out-of-range memory-guard-threshold for Application Health workflow test.'}
    $appHealthSeeded=$true
   }
   Write-Output "Checking route workflow: $page"
   Invoke-ControlById 'PrimaryPreviewButton'
   try {
    $wfPrev=Wait-RouteWorkflowStatus '^(?:PreviewReady:|PreviewVerified=True)' 35
   } catch {
    # Only a preview rejected by the OS capability check may be recorded as
    # unavailable. No apply or rollback is invoked for this route.
    if(-not $AllowUnavailableCapabilities -or $_.Exception.Message -notmatch "Error: HBX-CAP-0001:") { throw }
    $reason=$_.Exception.Message
    Write-Warning "Route '$page' capability unavailable: $reason"
    $routeActionChecks += [pscustomobject]@{route=$page;passed=$false;capabilityUnavailable=$true;reason=$reason}
    $allRouteWorkflowChecks += [pscustomobject]@{route=$page;kind='CapabilityUnavailable';passed=$false;reason=$reason}
    continue
   }
   Invoke-ControlById 'PrimaryActionButton'
   $wfApply=Wait-RouteWorkflowStatus '^(?:Verified:|AlreadyDesiredState:|ElevationBoundaryOnly:)' 35
   $txMatch=[regex]::Match($wfApply,'TxId=([^\s|;]+)')
   $evMatch=[regex]::Match($wfApply,'Evidence=(.+)$')
   $txId=if($txMatch.Success){$txMatch.Groups[1].Value.Trim()}else{''}
   $evPath=if($evMatch.Success){$evMatch.Groups[1].Value.Trim()}else{''}
   $evExists=($evPath.Length -gt 0) -and (Test-Path -LiteralPath $evPath)
   if(!$txId -or !$evExists){throw "Route '$page' Apply did not produce valid TxId/Evidence. TxId='$txId' Evidence='$evPath' Status='$wfApply'"}
   $evObj=Get-Content -LiteralPath $evPath -Raw | ConvertFrom-Json
   if($evObj.Route -ne $page){throw "Route evidence mismatch: expected '$page', observed '$($evObj.Route)' (TxId='$txId')."}
   $isElev=($wfApply -cmatch '^ElevationBoundaryOnly:')
   $isAlreadyDesired=($wfApply -cmatch '^AlreadyDesiredState:')
   Invoke-ControlById 'VerifyPrimaryActionButton'
   $wfVerify=Wait-RouteWorkflowStatus '^Verify=PASS' 30
   $rbExecuted=$false
   $restoredVerified=$false
   if(-not $isElev -and -not $isAlreadyDesired){
    Invoke-ControlById 'RollbackPrimaryActionButton'
    $null=Wait-RouteWorkflowStatus '^Rollback=Restored.*RestoredVerified=True' 35
    $rbExecuted=$true
    $restoredVerified=$true
   }
   $rowPassed=($txId.Length -gt 0) -and $evExists -and ($wfVerify -cmatch '^Verify=PASS') -and ($restoredVerified -or $isElev -or $isAlreadyDesired)
   if($isElev -and (-not $evObj.ProtectedTargetBlocked -or -not $evObj.ElevationBoundaryOnly)){$rowPassed=$false}
   $archivedEvidence=$null
   $archivedSha=$null
   if($rowPassed -and $strictEvidenceRoot){
    $archiveName=$txId+'.json'
    $archivePath=Join-Path $strictEvidenceRoot $archiveName
    Copy-Item -LiteralPath $evPath -Destination $archivePath -Force
    $archivedEvidence='evidence/release-candidate/'+$releaseManifestSha256+'/ui/'+$archiveName
    $archivedSha=(Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash
   }
   $routeActionChecks += [pscustomobject]@{
    route=$page
    actionId=$evObj.ActionId
    txId=$txId
    evidencePath=$evPath
    evidenceExists=$evExists
    archivedEvidence=$archivedEvidence
    archivedSha256=$archivedSha
    statusObserved=$wfApply
    previewVerified=($wfPrev -cmatch '^(?:PreviewReady:|PreviewVerified=True)')
    verifyPassed=($wfVerify -cmatch '^Verify=PASS')
    rollbackExecuted=$rbExecuted
    restoredVerified=$restoredVerified
    elevationBoundaryOnly=$isElev
    protectedTargetBlocked=[bool]$evObj.ProtectedTargetBlocked
    alreadyDesiredState=$isAlreadyDesired
    passed=$rowPassed
   }
   if(-not $rowPassed){throw "Route '$page' 4-step workflow check failed: $wfApply | $wfVerify"}
   $allRouteWorkflowChecks += [pscustomobject]@{route=$page;kind='Actionable';actionId=$evObj.ActionId;txId=$txId;evidenceExists=$evExists;verifyPassed=($wfVerify -cmatch '^Verify=PASS');passed=$rowPassed}
  }finally{
   if($preBoostTxId){
    & $hbxCliSrc rollback $preBoostTxId --yes --data-dir $DataDirectory | Out-Null
    if($LASTEXITCODE -ne 0){throw "Failed to rollback pre-snapshot boost tx $preBoostTxId"}
   }
   if($preSnapTxId){
    & $hbxCliSrc rollback $preSnapTxId --yes --data-dir $DataDirectory | Out-Null
    if($LASTEXITCODE -ne 0){throw "Failed to rollback pre-restore snapshot tx $preSnapTxId"}
   }
   if($appHealthSeeded){
    $smokeDb=Join-Path $DataDirectory 'hyperboostx.db'
    @'
import sqlite3, sys
conn = sqlite3.connect(sys.argv[1], timeout=10)
try:
    orig = sys.argv[2]
    if orig == "__ABSENT__":
        conn.execute("DELETE FROM settings WHERE key='memory-guard-threshold'")
    else:
        conn.execute("INSERT OR REPLACE INTO settings(key, value) VALUES ('memory-guard-threshold', ?)", (orig,))
    conn.commit()
finally:
    conn.close()
'@ | python - $smokeDb $appHealthOrigThresh | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Failed to restore memory-guard-threshold after Application Health workflow test.'}
   }
  }
 }else{
  Invoke-ControlById 'PrimaryPreviewButton'
  $diagPrev=Wait-RouteWorkflowStatus '^(?:PreviewReady:|PreviewVerified=True)' 45
  Invoke-ControlById 'PrimaryActionButton'
  $diagApply=Wait-RouteWorkflowStatus '^Verified:' 60
  $dtxMatch=[regex]::Match($diagApply,'TxId=([^\s|;]+)')
  $devMatch=[regex]::Match($diagApply,'Evidence=(.+)$')
  $dtxId=if($dtxMatch.Success){$dtxMatch.Groups[1].Value.Trim()}else{''}
  $devPath=if($devMatch.Success){$devMatch.Groups[1].Value.Trim()}else{''}
  $devExists=($devPath.Length -gt 0) -and (Test-Path -LiteralPath $devPath)
  if(!$dtxId -or !$devExists){throw "Diagnostic route '$page' Apply did not produce TxId/Evidence: $diagApply"}
  Invoke-ControlById 'VerifyPrimaryActionButton'
  $diagVerify=Wait-RouteWorkflowStatus '^Verify=PASS' 35
  $allRouteWorkflowChecks += [pscustomobject]@{route=$page;kind='ActiveDiagnostic';actionId="diagnostic.$($page.ToLowerInvariant())";txId=$dtxId;evidenceExists=$devExists;verifyPassed=($diagVerify -cmatch '^Verify=PASS');passed=$true}
 }
 if($page -eq 'Dashboard'){
  Invoke-ControlById 'FavoriteRouteButton'; Start-Sleep -Milliseconds 120
  Invoke-ControlById 'FavoriteRouteButton'; Start-Sleep -Milliseconds 120
  Invoke-ControlById 'ToggleMiniMonitorButton'
  $miniIdCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'MONITOR MINI')
  $miniEnCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'MINI MONITOR')
  $miniDeadline=[DateTime]::UtcNow.AddSeconds(5)
  $miniVis=$false
  while([DateTime]::UtcNow -lt $miniDeadline){
   if(($null -ne $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$miniIdCond)) -or ($null -ne $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$miniEnCond))){$miniVis=$true;break}
   Start-Sleep -Milliseconds 120
  }
  Invoke-ControlById 'ToggleMiniMonitorButton'; Start-Sleep -Milliseconds 100
  Invoke-ControlById 'TabEvidenceButton'; Start-Sleep -Milliseconds 120
  Invoke-ControlById 'TabHistoryButton'; Start-Sleep -Milliseconds 120
  Invoke-ControlById 'TabHelpButton'; Start-Sleep -Milliseconds 120
  Invoke-ControlById 'TabWorkspaceButton'; Start-Sleep -Milliseconds 120
  $prototypeUxChecks += [pscustomobject]@{check='DashboardFavoriteMiniMonitorAndTabs';miniMonitorRendered=$miniVis;passed=$miniVis}
  if(-not $miniVis){throw 'MiniMonitorOverlay did not appear when ToggleMiniMonitorButton was clicked.'}
 }
 if($page -eq 'Advanced Tweaks'){
  Invoke-ControlById 'RefreshAdvancedTweaksButton'
  $d=[DateTime]::UtcNow.AddSeconds(25); while((Get-GridRowCount 'AdvancedTweaksGrid') -lt 1 -and [DateTime]::UtcNow -lt $d){Start-Sleep -Milliseconds 150}
  if((Get-GridRowCount 'AdvancedTweaksGrid') -lt 1){throw 'AdvancedTweaksGrid returned no analyzed rows.'}
 }
 if($page -eq 'Hardware Tuner'){
  Invoke-ControlById 'RefreshHardwareTunerButton'
  Wait-AppIdle 30
 }
 if($page -eq 'CPU Turbo Diagnostics'){
  Invoke-ControlById 'SamplePerCorePdhButton'
  $d=[DateTime]::UtcNow.AddSeconds(25); while((Get-GridRowCount 'PerCoreTurboGrid') -lt 1 -and [DateTime]::UtcNow -lt $d){Start-Sleep -Milliseconds 150}
  if((Get-GridRowCount 'PerCoreTurboGrid') -lt 1){throw 'PerCoreTurboGrid returned no PDH logical-core samples.'}
 }
 if($page -eq 'Hardware Vendor Center'){
  Invoke-ControlById 'ScanVendorSuitesButton'
  $d=[DateTime]::UtcNow.AddSeconds(30); while((Get-GridRowCount 'VendorSuitesGrid') -lt 8 -and [DateTime]::UtcNow -lt $d){Start-Sleep -Milliseconds 150}
  if((Get-GridRowCount 'VendorSuitesGrid') -lt 8){throw 'VendorSuitesGrid expected >= 8 vendor suites.'}
 }
 if($page -eq 'Windows Update'){
  Invoke-ControlById 'LoadStructuredUpdatesButton'
  Wait-AppIdle 30
 }
 if($page -eq 'Repair & Troubleshooting'){
  Invoke-ControlById 'RunRepairDiagnosisButton'
  Wait-AppIdle 30
 }
 if($page -eq 'Activity & Notifications'){
  $gridCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'ActivityHistoryGrid')
  if(!$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$gridCondition)){throw 'Action activity grid is unavailable.'}
  Set-ValueById 'NotificationSearch' 'HBX-TEST'
  Invoke-ControlById 'ClearNotificationFiltersButton'
  Invoke-ControlById 'RefreshActivityButton'
  $restartCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'PendingRestartSummary')
  $restart=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$restartCondition)
  if(!$restart){throw 'Pending restart observation is unavailable.'}
  $noticeDeadline=[DateTime]::UtcNow.AddSeconds(20)
  while((Get-GridRowCount 'SystemNoticesGrid') -lt 1 -and [DateTime]::UtcNow -lt $noticeDeadline){Start-Sleep -Milliseconds 100}
  if((Get-GridRowCount 'SystemNoticesGrid') -lt 1){throw 'System notices provider did not return its scope or availability observation.'}
  $notificationRows=Get-GridRowCount 'NotificationHistoryGrid'
  if($notificationRows -gt 0){
   $notificationGrid=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$gridCondition)
   if(!$notificationGrid -or !(Select-FirstGridRow $notificationGrid)){throw 'Notification history row could not be selected.'}
   Invoke-ControlById 'MarkNotificationRead'
  }
  $markAllCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'MarkAllNotificationsRead')
  $markAllControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$markAllCondition)
  if($markAllControl -and $markAllControl.Current.IsEnabled){Invoke-ControlById 'MarkAllNotificationsRead'}
 }
 if($page -eq 'DNS & Latency'){
  $hostCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'NetworkTestHost')
  $hostControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$hostCondition)
  $hostValue=$null
  if(!$hostControl -or !$hostControl.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$hostValue)){throw 'DNS test host input is unavailable.'}
  $hostValue.SetValue('localhost')
  Invoke-ControlById 'ResolveDnsButton'
  $resolvedCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Resolved')
  $deadline=[DateTime]::UtcNow.AddSeconds(10)
  $resolved=$null
  while([DateTime]::UtcNow -lt $deadline){
   $resolved=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$resolvedCondition)
   if($resolved){break};Start-Sleep -Milliseconds 100
  }
  if(!$resolved){throw 'DNS command did not report a successful localhost resolution.'}
 }
 if($page -eq 'HyperBoost Score'){
  Invoke-ControlById 'ScanButton'
  $deadline=[DateTime]::UtcNow.AddSeconds(20);$scoreRows=0
  while([DateTime]::UtcNow -lt $deadline){
   $scoreRows=Get-GridRowCount 'ObservationFacts'
   if($scoreRows -ge 5){break};Start-Sleep -Milliseconds 100
  }
  if($scoreRows -lt 5){throw "HyperBoost Score did not render its measured score and methodology rows: rows=$scoreRows"}
 }
 if($page -eq 'Duplicate & Large Files'){
  $rootCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'FileAnalysisRoot')
  $rootControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$rootCondition);$rootPattern=$null
  if(!$rootControl -or !$rootControl.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$rootPattern)){throw 'File analysis root input is unavailable.'}
  $thresholdCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'LargeFileThreshold')
  $thresholdControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$thresholdCondition);$thresholdPattern=$null
  if(!$thresholdControl -or !$thresholdControl.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$thresholdPattern)){throw 'Large file threshold input is unavailable.'}
  $rootPattern.SetValue($fileAnalysisFixture);$thresholdPattern.SetValue('1');Invoke-ControlById 'RunFileAnalysisButton'
  $deadline=[DateTime]::UtcNow.AddSeconds(30);$duplicateRows=0;$largeRows=0
  while([DateTime]::UtcNow -lt $deadline){$duplicateRows=Get-GridRowCount 'DuplicateGroupsGrid';$largeRows=Get-GridRowCount 'LargeFilesGrid';if($duplicateRows -gt 0 -and $largeRows -eq 2){break};Start-Sleep -Milliseconds 150}
  if($duplicateRows -le 0 -or $largeRows -ne 2){throw "File analysis did not render expected duplicate/large-file rows: duplicate=$duplicateRows large=$largeRows"}
  if((Get-FileHash (Join-Path $fileAnalysisFixture 'duplicate-a.bin')).Hash -ne (Get-FileHash (Join-Path $fileAnalysisFixture 'duplicate-b.bin')).Hash){throw 'File analysis fixture changed during the read-only scan.'}
 }
 if($page -eq 'App Load Optimizer'){
  Invoke-ControlById 'ScanButton'
  $deadline=[DateTime]::UtcNow.AddSeconds(30);$inventoryRows=0
  while([DateTime]::UtcNow -lt $deadline){$inventoryRows=Get-GridRowCount 'ObservationFacts';if($inventoryRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($inventoryRows -le 0){throw 'App Load installed-application inventory did not render results.'}
  $pathCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'AppLoadExecutable')
  $pathControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$pathCondition);$pathPattern=$null
  if(!$pathControl -or !$pathControl.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$pathPattern)){throw 'App Load executable input is unavailable.'}
  $measurementTarget=Join-Path (Split-Path -Parent $Executable) 'HyperBoostX.Worker.exe'
  if(!(Test-Path -LiteralPath $measurementTarget)){throw 'Packaged worker fixture for App Load measurement is missing.'}
  $pathPattern.SetValue($measurementTarget)
  Invoke-ControlById 'MeasureAppLoadButton'
  Invoke-SettingsConfirmation $true
  $deadline=[DateTime]::UtcNow.AddSeconds(20);$measured=$null
  $measuredCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Process created')
  while([DateTime]::UtcNow -lt $deadline){$measured=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$measuredCondition);if($measured){break};Start-Sleep -Milliseconds 150}
  if(!$measured){throw 'App Load measurement did not render a measured process-creation result.'}
 }
 if($page -eq 'RGB Software Detector'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$rgbRows=0
  while([DateTime]::UtcNow -lt $deadline){$rgbRows=Get-GridRowCount 'ObservationFacts';if($rgbRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($rgbRows -le 0){throw 'RGB Software Detector returned no visible observation or explicit no-match result.'}
 }
 if($page -eq 'MSI Safe Optimizer'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$msiRows=0
  while([DateTime]::UtcNow -lt $deadline){$msiRows=Get-GridRowCount 'ObservationFacts';if($msiRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($msiRows -le 0){throw 'MSI Safe Optimizer returned no safety policy or MSI observation.'}
 }
 if($page -eq 'Overlay Conflict Detector'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$overlayRows=0
  while([DateTime]::UtcNow -lt $deadline){$overlayRows=Get-GridRowCount 'ObservationFacts';if($overlayRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($overlayRows -le 0){throw 'Overlay Conflict Detector returned no visible observation or explicit no-match result.'}
 }
 if($page -eq 'Boot Optimizer'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$bootRows=0
  while([DateTime]::UtcNow -lt $deadline){$bootRows=Get-GridRowCount 'ObservationFacts';if($bootRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($bootRows -le 0){throw 'Boot Optimizer returned no boot-history or explicit provider result.'}
 }
 if($page -eq 'Drive Optimization'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$driveRows=0
  while([DateTime]::UtcNow -lt $deadline){$driveRows=Get-GridRowCount 'ObservationFacts';if($driveRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($driveRows -le 0){throw 'Drive Optimization returned no storage-policy or explicit provider result.'}
 }
 if($page -eq 'LCD Performance Guard'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$lcdRows=0
  while([DateTime]::UtcNow -lt $deadline){$lcdRows=Get-GridRowCount 'ObservationFacts';if($lcdRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($lcdRows -le 0){throw 'LCD Performance Guard returned no policy or process observation.'}
 }
 if($page -eq 'Stutter Analyzer'){
  Set-SettingsFileDialogPath 'ImportFrametimeButton' $frametimeFixture
  $deadline=[DateTime]::UtcNow.AddSeconds(20);$fpsResult=$null
  $fpsCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Average FPS')
  while([DateTime]::UtcNow -lt $deadline){$fpsResult=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$fpsCondition);if($fpsResult){break};Start-Sleep -Milliseconds 150}
  if(!$fpsResult){throw 'Stutter Analyzer did not render calculated Average FPS.'}
 }
 if($page -eq 'FPS & Frame Time'){
  $inspectCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'InspectFrameCaptureButton')
  $inspectControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$inspectCondition)
  if($inspectControl -and $inspectControl.Current.IsEnabled){
   Invoke-ControlById 'InspectFrameCaptureButton'
   $deadline=[DateTime]::UtcNow.AddSeconds(20);$fpsRows=0
   while([DateTime]::UtcNow -lt $deadline){$fpsRows=Get-GridRowCount 'ObservationFacts';if($fpsRows -gt 0){break};Start-Sleep -Milliseconds 150}
   if($fpsRows -le 0){throw 'FPS & Frame Time did not render PresentMon availability/provenance evidence.'}
  }
 }
 if($page -in @('Advanced Tweaks','Hardware Tuner')){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$capRows=0
  while([DateTime]::UtcNow -lt $deadline){$capRows=Get-GridRowCount 'ObservationFacts';if($capRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($capRows -le 0){throw "$page dedicated capability report returned no visible evidence."}
 }
 if($page -eq 'Repair & Troubleshooting'){
  Invoke-ControlById 'SfcVerifyOnlyButton'
  # SFC can take several minutes on a hosted Windows runner. Existing report
  # rows may belong to the previous workflow, so wait for the new status.
  $deadline=[DateTime]::UtcNow.AddSeconds(600);$sfcDone=$false
  while([DateTime]::UtcNow -lt $deadline){
   if($search.Current.IsEnabled -and $status.Current.Name -match 'SFC /verifyonly finished'){ $sfcDone=$true; break }
   Start-Sleep -Milliseconds 250
  }
  if(!$sfcDone){throw "Repair SFC verification did not finish: $($status.Current.Name)"}
  if((Get-GridRowCount 'ObservationFacts') -le 0){throw 'Repair SFC verification did not render output or PermissionRequired evidence.'}
  Invoke-ControlById 'RunNetworkResetPreviewButton';$deadline=[DateTime]::UtcNow.AddSeconds(20);$previewDone=$false
  while([DateTime]::UtcNow -lt $deadline){if($status.Current.Name -match 'MTU entries|default routes'){ $previewDone=$true; break };Start-Sleep -Milliseconds 150}
  Record-UiActionResult $page 'script.network.mtu_check' 'RunNetworkResetPreviewButton' 'MTU entries|default routes' $status.Current.Name
  if(!$previewDone){throw "Repair network-reset preview did not update status: $($status.Current.Name)"}
 }
 if($page -eq 'Trust Center'){
  Invoke-ControlById 'DetectExternalToolsButton';$deadline=[DateTime]::UtcNow.AddSeconds(25);$toolRows=0
  while([DateTime]::UtcNow -lt $deadline){$toolRows=Get-GridRowCount 'ExternalToolsGrid';if($toolRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($toolRows -lt 21){throw "Trust Center ExternalToolsGrid expected 21 allowlisted tools, observed $toolRows."}
  Invoke-ControlById 'RunScriptVerifyHashesButton';$deadline=[DateTime]::UtcNow.AddSeconds(25);$hashDone=$false
  while([DateTime]::UtcNow -lt $deadline){if($status.Current.Name -match 'Script backend manifest|scripts'){ $hashDone=$true; break };Start-Sleep -Milliseconds 150}
  Record-UiActionResult $page 'script.trust.verify_acl' 'RunScriptVerifyHashesButton' 'Script backend manifest|scripts' $status.Current.Name
  if(!$hashDone){throw "Trust Center script manifest verification did not succeed: $($status.Current.Name)"}
  Invoke-ControlById 'RunTrustIntegrityRepairButton';$deadline=[DateTime]::UtcNow.AddSeconds(25);$trustDone=$false
  while([DateTime]::UtcNow -lt $deadline){if($status.Current.Name -cmatch '^(?:Verified|AlreadyDesiredState): Script manifest'){ $trustDone=$true; break };Start-Sleep -Milliseconds 150}
  Record-UiActionResult $page 'trust.integrity.audit_repair' 'RunTrustIntegrityRepairButton' '^(?:Verified|AlreadyDesiredState): Script manifest' $status.Current.Name
  if(!$trustDone){throw "Trust Center integrity repair did not succeed: $($status.Current.Name)"}
 }
 if($page -eq 'Emergency Recovery'){
  Invoke-ControlById 'CleanupOrphanTransactionsButton';$deadline=[DateTime]::UtcNow.AddSeconds(25);$recDone=$false
  while([DateTime]::UtcNow -lt $deadline){if($status.Current.Name -cmatch '^(?:Verified|AlreadyDesiredState):'){ $recDone=$true; break };Start-Sleep -Milliseconds 150}
  Record-UiActionResult $page 'application.journal.cleanup_orphans' 'CleanupOrphanTransactionsButton' '^(?:Verified|AlreadyDesiredState):' $status.Current.Name
  if(!$recDone){throw "Emergency Recovery orphan cleanup did not complete cleanly: $($status.Current.Name)"}
 }
 if($page -eq 'Research Mode'){
  Set-ValueById 'ResearchExperiment' 'UI smoke experiment';Set-ValueById 'ResearchWorkload' 'Fixed workload';Set-ValueById 'ResearchMetric' 'Average FPS';Set-ValueById 'ResearchValue' '100';Set-ValueById 'ResearchUnit' 'FPS'
  Invoke-ControlById 'SaveResearchTrialButton'
  $analyzeCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'AnalyzeResearchButton')
  $deadline=[DateTime]::UtcNow.AddSeconds(10);$analyzeControl=$null
  while([DateTime]::UtcNow -lt $deadline){$analyzeControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$analyzeCondition);if($analyzeControl -and $analyzeControl.Current.IsEnabled){break};Start-Sleep -Milliseconds 100}
  if(!$analyzeControl -or !$analyzeControl.Current.IsEnabled){throw 'Research Mode did not enable analysis after saving a trial.'}
  Invoke-ControlById 'AnalyzeResearchButton';$deadline=[DateTime]::UtcNow.AddSeconds(20);$researchRows=0
  while([DateTime]::UtcNow -lt $deadline){$researchRows=Get-GridRowCount 'ObservationFacts';if($researchRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($researchRows -le 0){throw 'Research Mode did not render the saved variant summary.'}
 }
 if($page -eq 'Scheduled Automation'){
  Set-ValueById 'AutomationName' 'UI smoke scheduled scan';Set-ValueById 'AutomationInterval' '60';Set-ValueById 'AutomationCooldown' '60';Invoke-ControlById 'AddAutomationRuleButton'
  $deadline=[DateTime]::UtcNow.AddSeconds(10);$ruleRows=0
  while([DateTime]::UtcNow -lt $deadline){$ruleRows=Get-GridRowCount 'AutomationRulesGrid';if($ruleRows -gt 0){break};Start-Sleep -Milliseconds 100}
  if($ruleRows -le 0){throw 'Scheduled Automation did not persist a paused rule.'}
  Invoke-ControlById 'EnableAutomationRuleButton';Start-Sleep -Milliseconds 200;Invoke-ControlById 'EmergencyStopAutomationButton'
 }
 if($page -eq 'Update Center'){
  Invoke-ControlById 'InspectCurrentPackageButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$hashResult=$null
  $hashCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'SHA-256')
  while([DateTime]::UtcNow -lt $deadline){$hashResult=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$hashCondition);if($hashResult){break};Start-Sleep -Milliseconds 150}
  if(!$hashResult){throw 'Update Center did not render package SHA-256 evidence.'}
 }
 if($page -eq 'Plugin Manager'){
  Invoke-ControlById 'ReviewPluginsButton';$deadline=[DateTime]::UtcNow.AddSeconds(20);$pluginRows=0
  while([DateTime]::UtcNow -lt $deadline){$pluginRows=Get-GridRowCount 'ObservationFacts';if($pluginRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($pluginRows -le 0){throw 'Plugin Manager did not render its fail-closed inventory result.'}
 }
 if($page -eq 'Network Profiles'){
  Invoke-ControlById 'ScanButton';$deadline=[DateTime]::UtcNow.AddSeconds(30);$profileRows=0
  while([DateTime]::UtcNow -lt $deadline){$profileRows=Get-GridRowCount 'ObservationFacts';if($profileRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($profileRows -le 0){throw 'Network Profiles did not render its measured preview.'}
 }
 if($page -in @('Windows Services','Scheduled Tasks')){
  $loadButton=if($page -eq 'Windows Services'){'LoadServicesDetailedButton'}else{'LoadScheduledTasksDetailedButton'}
  $detailGrid=if($page -eq 'Windows Services'){'ServicesDetailedGrid'}else{'ScheduledTasksDetailedGrid'}
  Invoke-ControlById $loadButton
  $deadline=[DateTime]::UtcNow.AddSeconds(30);$detailRows=0
  while([DateTime]::UtcNow -lt $deadline){$detailRows=Get-GridRowCount $detailGrid;if($detailRows -gt 0){break};Start-Sleep -Milliseconds 150}
  if($detailRows -le 0){throw "$page dedicated inventory grid returned no rows."}
  $detailCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$detailGrid)
  $detailControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$detailCondition)
  if(!$detailControl -or !(Select-FirstGridRow $detailControl)){throw "$page inventory row could not be selected."}
  Start-Sleep -Milliseconds 150
 }
 if($page -eq 'Test Center'){
  Invoke-ControlById 'RunSafeTestsButton'
  $deadline=[DateTime]::UtcNow.AddSeconds(30)
  $rowCount=0
  while([DateTime]::UtcNow -lt $deadline){
   $rowCount=Get-GridRowCount 'TestResultsGrid'
   if($rowCount -gt 0){break};Start-Sleep -Milliseconds 150
  }
  if($rowCount -le 0){throw 'Safe Test Center did not produce visible results.'}
  $gridCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'TestResultsGrid')
  $grid=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$gridCondition)
  if(!$grid -or !(Select-FirstGridRow $grid)){throw 'Safe Test Center results could not be selected.'}
  $detailCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'TestResultDetails')
  $deadline=[DateTime]::UtcNow.AddSeconds(5)
  $detail=$null
  while([DateTime]::UtcNow -lt $deadline){
   $detail=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$detailCondition)
   if($detail -and $detail.Current.Name -like '*application.runtime*'){break};Start-Sleep -Milliseconds 100
  }
  if(!$detail -or $detail.Current.Name -notlike '*application.runtime*'){throw 'Safe Test Center timestamped result details were not rendered.'}
  Invoke-ControlById 'RepairAppConfigButton';$deadline=[DateTime]::UtcNow.AddSeconds(20);$cfgDone=$false
  while([DateTime]::UtcNow -lt $deadline){if($status.Current.Name -cmatch '^(?:Verified|AlreadyDesiredState): Configuration'){ $cfgDone=$true; break };Start-Sleep -Milliseconds 150}
  Record-UiActionResult $page 'application.config.repair' 'RepairAppConfigButton' '^(?:Verified|AlreadyDesiredState): Configuration' $status.Current.Name
  if(!$cfgDone){throw "Test Center config repair did not verify cleanly: $($status.Current.Name)"}
 }
 if($page -eq 'Settings'){
  foreach($id in @('ExportSettingsButton','ImportSettingsButton','ResetSettingsButton')){
   $controlCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id)
   $btnDeadline=[DateTime]::UtcNow.AddSeconds(20)
   $control=$null;$invoke=$null
   while([DateTime]::UtcNow -lt $btnDeadline){
    $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$controlCondition)
    if($control -and $control.Current.IsEnabled -and $control.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){break}
    Start-Sleep -Milliseconds 100
   }
   if(!$control -or !$control.Current.IsEnabled -or !$invoke){throw "Settings workflow control is unavailable: $id"}
  }
  $settingsFile=Join-Path $OutputDirectory 'settings-roundtrip.json'
  if(Test-Path -LiteralPath $settingsFile){Remove-Item -LiteralPath $settingsFile -Force}
  Set-SettingsFileDialogPath 'ExportSettingsButton' $settingsFile
  $deadline=[DateTime]::UtcNow.AddSeconds(10)
  while([DateTime]::UtcNow -lt $deadline -and !(Test-Path -LiteralPath $settingsFile)){Start-Sleep -Milliseconds 100}
  if(!(Test-Path -LiteralPath $settingsFile)){throw 'Settings export did not create its selected file.'}
  $exportedJson=Get-Content -LiteralPath $settingsFile -Raw
  $exported=ConvertFrom-Json -InputObject $exportedJson
  $expectedProperties=@('Goal','Language','Mode','SchemaVersion','SidebarCollapsed','Theme')
  if(@($exported.PSObject.Properties.Name | Sort-Object) -join ',' -ne (@($expectedProperties | Sort-Object) -join ',')){throw 'Settings export contains an unexpected document shape.'}
  if($exportedJson -match '(?i)credential|secret|token|password'){throw 'Settings export contains a credential-like field.'}
  $settingsFlowEvidence=[ordered]@{
   settingsExported=$true
   exportedProperties=@($expectedProperties)
   credentialLikeFieldsExcluded=$true
   importFileDialogCancellationPreservedPreferences=$false
   importWithApprovalRestoredExportedTheme=$false
   resetDeclinePreservedPreferences=$false
   resetApprovalRestoredDefaults=$false
   defaultsPersistedAfterRestart=$false
   singleInstanceSecondLaunchActivatedExisting=$false
   distinctDataDirectoryRunsSeparateInstance=$false
  }
  Select-ComboOptionById 'ThemeSelection' 'Light'
  Cancel-SettingsFileDialog 'ImportSettingsButton'
  if((Get-SelectedComboOptionById 'ThemeSelection') -ne 'Light'){throw 'Canceling settings import changed the active preferences.'}
  $settingsFlowEvidence.importFileDialogCancellationPreservedPreferences=$true
  Set-SettingsFileDialogPath 'ImportSettingsButton' $settingsFile
  Invoke-SettingsConfirmation $true
  $deadline=[DateTime]::UtcNow.AddSeconds(10)
  while([DateTime]::UtcNow -lt $deadline){
   if((Get-SelectedComboOptionById 'ThemeSelection') -eq 'Dark'){break}
   Start-Sleep -Milliseconds 100
  }
  if((Get-SelectedComboOptionById 'ThemeSelection') -ne 'Dark'){throw 'Settings import did not restore the exported theme.'}
  $settingsFlowEvidence.importWithApprovalRestoredExportedTheme=$true
  Select-ComboOptionById 'ThemeSelection' 'Light'
  Invoke-ControlById 'ResetSettingsButton'
  Invoke-SettingsConfirmation $false
  if((Get-SelectedComboOptionById 'ThemeSelection') -ne 'Light'){throw 'Declining settings reset changed the active preferences.'}
  $settingsFlowEvidence.resetDeclinePreservedPreferences=$true
  Invoke-ControlById 'ResetSettingsButton'
  Invoke-SettingsConfirmation $true
  $deadline=[DateTime]::UtcNow.AddSeconds(10)
  while([DateTime]::UtcNow -lt $deadline){
   if((Get-SelectedComboOptionById 'ThemeSelection') -eq 'Dark'){break}
   Start-Sleep -Milliseconds 100
  }
  if((Get-SelectedComboOptionById 'ThemeSelection') -ne 'Dark'){throw 'Confirmed settings reset did not restore defaults.'}
  $settingsFlowEvidence.resetApprovalRestoredDefaults=$true
  $search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Settings')
 }
 if($page -eq 'Dashboard'){$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')}
 Start-Sleep -Milliseconds 150
 if($page -in @('Dashboard','Game Boost Engine','Game Library','DNS & Latency')){
  $slug=$page.ToLowerInvariant() -replace '\s+','-'
  Save-WindowScreenshot (Join-Path $OutputDirectory ($slug+'.png'))
 }
 if($page -eq 'Dashboard'){
  Invoke-ControlById 'CreateDashboardSnapshotButton';$deadline=[DateTime]::UtcNow.AddSeconds(20);$snapDone=$false
  while([DateTime]::UtcNow -lt $deadline){if($status.Current.Name -cmatch '^(?:Verified|AlreadyDesiredState): Baseline snapshot'){ $snapDone=$true; break };Start-Sleep -Milliseconds 150}
  Record-UiActionResult $page 'application.snapshot.create' 'CreateDashboardSnapshotButton' '^(?:Verified|AlreadyDesiredState): Baseline snapshot' $status.Current.Name
  if(!$snapDone){throw "Dashboard snapshot creation did not verify cleanly: $($status.Current.Name)"}
  Invoke-ControlById 'ToggleSidebarButton'
  Start-Sleep -Milliseconds 200
  Save-WindowScreenshot (Join-Path $OutputDirectory 'dashboard-compact.png')
  Invoke-ControlById 'ToggleSidebarButton'
  Select-ComboOptionById 'ThemeSelection' 'Light'
  Save-WindowScreenshot (Join-Path $OutputDirectory 'dashboard-light.png')
  Select-ComboOptionById 'ThemeSelection' 'Dark'
 }
}
if($NavigationOnly){
 if($results.Count -ne 73 -or @($results | Where-Object {!$_.Selected}).Count -gt 0){throw 'Navigation-only smoke did not select all 73 routes.'}
 $results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'ui-navigation.json') -Encoding UTF8
 $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
 if(!$p.WaitForExit(10000)){throw 'Application did not exit cleanly after navigation-only smoke.'}
 if($smokeChild -and !$smokeChild.HasExited){Stop-Process -Id $smokeChild.Id -Force -ErrorAction SilentlyContinue}
 Write-Output 'Navigation-only UI smoke passed: 73/73 routes; no primary action, Windows mutation, or installer lifecycle was exercised.'
 return
}
Record-UiActionResult 'Settings' 'settings.roundtrip.import_reset' 'ResetSettingsButton' 'verified' 'Export/ImportCancel/ImportApprove/ResetDecline/ResetApprove verified'
if($results.Count -ne 73 -or @($results | Where-Object {!$_.Selected}).Count -gt 0){throw 'Not all 73 reference routes were selected by UI Automation.'}
$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Settings')
$settingsCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Settings')
$settingsItems=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$settingsCondition)
$settingsSelected=$false
foreach($item in $settingsItems){if($item.Current.AutomationId -notlike 'ui.*'){continue};$pattern=$null;if($item.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern)){$pattern.Select();$settingsSelected=$true;break}}
if(!$settingsSelected){throw 'Settings route could not be restored for the final screenshot.'}
$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
Start-Sleep -Milliseconds 150
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'ui-navigation.json') -Encoding UTF8
Save-WindowScreenshot (Join-Path $OutputDirectory 'settings.png')
$window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
if(!$p.WaitForExit(10000)){throw 'Application did not exit cleanly.'}
$p=Start-Process -FilePath $Executable -ArgumentList @('--data-dir',('"'+$DataDirectory+'"')) -PassThru
$pidCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)
$deadline=[DateTime]::UtcNow.AddSeconds(30)
$window=$null
while([DateTime]::UtcNow -lt $deadline){
 $window=$root.FindFirst([System.Windows.Automation.TreeScope]::Children,$pidCondition)
 if($window){break};Start-Sleep -Milliseconds 300
}
if(!$window){throw 'Application did not reopen with the isolated settings data.'}
$okDeadline=[DateTime]::UtcNow.AddSeconds(5)
$okDismissed=$false
while([DateTime]::UtcNow -lt $okDeadline -and !$okDismissed){
 $windows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidCondition)
 foreach($candidate in $windows){
  $okItems=$candidate.FindAll([System.Windows.Automation.TreeScope]::Descendants,$nameCondition)
  foreach($ok in $okItems){$invoke=$null;if($ok.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){$invoke.Invoke();$okDismissed=$true;break};if($ok.Current.NativeWindowHandle -ne 0){[HbxDialogNative]::SendMessage([IntPtr]$ok.Current.NativeWindowHandle,0xF5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null;$okDismissed=$true;break}}
  if($okDismissed){break}
 }
 if(!$okDismissed){Start-Sleep -Milliseconds 150}
}
Start-Sleep -Seconds 2
$windows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidCondition)
foreach($candidate in $windows){if($candidate.Current.AutomationId -eq 'HyperBoostXMain'){$window=$candidate}}
if((Get-SelectedComboOptionById 'ThemeSelection') -ne 'Dark'){throw 'Confirmed default preferences did not persist after application restart.'}
$settingsFlowEvidence.defaultsPersistedAfterRestart=$true
$windowPattern=$window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
$windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Minimized)
$second=Start-Process -FilePath $Executable -ArgumentList @('--data-dir',('"'+$DataDirectory+'"')) -PassThru
if(!$second.WaitForExit(10000)){throw 'Second application launch did not exit after requesting activation.'}
if($second.ExitCode -ne 0){throw "Second application launch failed with exit code $($second.ExitCode)."}
$deadline=[DateTime]::UtcNow.AddSeconds(5)
while([DateTime]::UtcNow -lt $deadline -and $windowPattern.Current.WindowVisualState -ne [System.Windows.Automation.WindowVisualState]::Normal){Start-Sleep -Milliseconds 100}
if($windowPattern.Current.WindowVisualState -ne [System.Windows.Automation.WindowVisualState]::Normal){throw 'Second launch did not restore the existing application window.'}
$settingsFlowEvidence.singleInstanceSecondLaunchActivatedExisting=$true
$distinctDataDirectory=Join-Path $OutputDirectory 'distinct-instance-data'
New-Item -ItemType Directory -Force -Path $distinctDataDirectory | Out-Null
$other=Start-Process -FilePath $Executable -ArgumentList @('--data-dir',('"'+$distinctDataDirectory+'"')) -PassThru
$otherPidCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$other.Id)
Start-Sleep -Milliseconds 700
$otherStartupWindows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$otherPidCondition)
foreach($candidate in $otherStartupWindows){
 $otherOkItems=$candidate.FindAll([System.Windows.Automation.TreeScope]::Descendants,$nameCondition)
 foreach($ok in $otherOkItems){
  $invoke=$null
  if($ok.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){$invoke.Invoke();break}
  if($ok.Current.NativeWindowHandle -ne 0){[HbxDialogNative]::SendMessage([IntPtr]$ok.Current.NativeWindowHandle,0xF5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null;break}
 }
}
$deadline=[DateTime]::UtcNow.AddSeconds(30)
$otherWindow=$null
while([DateTime]::UtcNow -lt $deadline){
 $otherWindows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$otherPidCondition)
 foreach($candidate in $otherWindows){if($candidate.Current.AutomationId -eq 'HyperBoostXMain'){$otherWindow=$candidate;break}}
 if($otherWindow){break}
 Start-Sleep -Milliseconds 200
}
if(!$otherWindow -or $other.HasExited){throw 'A distinct isolated data directory did not start an independent application instance.'}
Start-Sleep -Seconds 3
Stop-Process -Id $other.Id -Force
if(!$other.WaitForExit(10000)){throw 'Isolated independent-instance test process did not stop during test cleanup.'}
if($p.HasExited){throw 'Closing the distinct-data instance also terminated the original application.'}
$settingsFlowEvidence.distinctDataDirectoryRunsSeparateInstance=$true
$settingsFlowEvidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'settings-workflow.json') -Encoding UTF8
$idleDeadline=[DateTime]::UtcNow.AddSeconds(20)
$searchIdleCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'NavigationSearch')
while([DateTime]::UtcNow -lt $idleDeadline){
 $navSearch=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$searchIdleCondition)
 if($navSearch -and $navSearch.Current.IsEnabled){break}
 Start-Sleep -Milliseconds 200
}
$window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
if(!$p.WaitForExit(15000)){throw 'Restarted application did not exit cleanly.'}
if($smokeChild -and !$smokeChild.HasExited){Stop-Process -Id $smokeChild.Id -Force -ErrorAction SilentlyContinue}
$routePassedCount=@($routeActionChecks | Where-Object { $_.passed }).Count
$allRoutePassedCount=@($allRouteWorkflowChecks | Where-Object { $_.passed }).Count
$unavailableCount=@($allRouteWorkflowChecks | Where-Object { $_.kind -eq 'CapabilityUnavailable' }).Count
$deadMenuCount=73 - @($results | Where-Object { $_.Selected }).Count
$fullRbCount=@($routeActionChecks | Where-Object { $_.restoredVerified -and -not $_.elevationBoundaryOnly -and -not $_.alreadyDesiredState }).Count
$alreadyDesiredCount=@($routeActionChecks | Where-Object { $_.alreadyDesiredState }).Count
$elevBoundaryCount=@($routeActionChecks | Where-Object { $_.elevationBoundaryOnly }).Count
$uiCovPayload=[ordered]@{
 schemaVersion=5
 generatedBy='scripts/ui-smoke.ps1'
 measuredUtc=[DateTimeOffset]::UtcNow.ToString('o')
 provenance=[ordered]@{gitCommit=$sourceCommit;executableSha256=$exeSha256;releaseManifestSha256=$releaseManifestSha256}
 routesSelected=$results.Count
 allRouteWorkflowsTotal=$allRouteWorkflowChecks.Count
 allRouteWorkflowsPassed=$allRoutePassedCount
 capabilityUnavailableCount=$unavailableCount
 deadMenuCount=$deadMenuCount
 actionableRoutesTotal=$actionableMap.Count
 actionableRoutesPassed=$routePassedCount
 fullRollbackRoutesPassed=$fullRbCount
 alreadyDesiredRoutesPassed=$alreadyDesiredCount
 elevationBoundaryRoutesPassed=$elevBoundaryCount
 prototypeUxChecks=$prototypeUxChecks
 actionChecksTotal=$actionResults.Count
 actionChecksPassed=@($actionResults | Where-Object { $_.verified }).Count
 checks=$actionResults
 routeChecks=$routeActionChecks
 allRouteChecks=$allRouteWorkflowChecks
}
$uiCovJson=$uiCovPayload | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText((Join-Path $OutputDirectory 'ui-action-coverage.json'),$uiCovJson,[System.Text.UTF8Encoding]::new($false))
if($unavailableCount -eq 0 -and ![string]::IsNullOrWhiteSpace($ActionCoverageOutput)){
 New-Item -ItemType Directory -Force -Path (Split-Path -Parent $ActionCoverageOutput) | Out-Null
 [System.IO.File]::WriteAllText($ActionCoverageOutput,$uiCovJson,[System.Text.UTF8Encoding]::new($false))
}
if(@($actionResults | Where-Object { -not $_.verified }).Count -gt 0){throw 'One or more UI action invocations failed verification.'}
if($allRouteWorkflowChecks.Count -ne 73 -or ($allRoutePassedCount + $unavailableCount) -ne 73 -or $deadMenuCount -ne 0){throw "Route workflow smoke incomplete: $allRoutePassedCount/73 passed, unavailable=$unavailableCount, deadMenuCount=$deadMenuCount."}
if($unavailableCount -gt 0 -and -not $AllowUnavailableCapabilities){throw "Strict UI smoke requires all 73 workflows; unavailable=$unavailableCount."}
if($actionableMap.Count -lt 65 -or ($routePassedCount + $unavailableCount) -ne $actionableMap.Count){throw "Actionable route smoke incomplete: $routePassedCount/$($actionableMap.Count) passed."}
Write-Output 'Settings workflows passed: export/privacy, import cancel/approval, reset decline/approval, persistence after restart.'
Write-Output 'Single-instance workflows passed: duplicate launch activated existing window; distinct data directory launched separately and was stopped by test cleanup.'
Write-Output ('UI smoke completed: '+$results.Count+' reference routes; '+$allRoutePassedCount+'/73 verified workflows, '+$unavailableCount+' unavailable (deadMenuCount='+$deadMenuCount+'); '+$routePassedCount+'/'+$actionableMap.Count+' actionable route workflows (rollback='+$fullRbCount+', alreadyDesired='+$alreadyDesiredCount+', elevBoundary='+$elevBoundaryCount+'); exit code '+$p.ExitCode)
