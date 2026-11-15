param([string]$Executable,[string]$DataDirectory,[string]$OutputDirectory,[string]$NavigationCatalog=(Join-Path $PSScriptRoot '..\src\HyperBoostX.App\Assets\navigation.json'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class HbxDialogNative { [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
function Save-WindowScreenshot([string]$Path){
 [HbxDialogNative]::SetForegroundWindow([IntPtr]$window.Current.NativeWindowHandle) | Out-Null
 Start-Sleep -Milliseconds 150
 $bounds=$window.Current.BoundingRectangle
 $bitmap=New-Object System.Drawing.Bitmap([int]$bounds.Width,[int]$bounds.Height)
 $graphics=[System.Drawing.Graphics]::FromImage($bitmap)
 try{$graphics.CopyFromScreen([int]$bounds.X,[int]$bounds.Y,0,0,$bitmap.Size);$bitmap.Save($Path)}
 finally{$graphics.Dispose();$bitmap.Dispose()}
}
function Invoke-ControlById([string]$AutomationId){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $pattern=$null
 if(!$control -or !$control.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$pattern)){throw "Control is not invokable: $AutomationId"}
 $pattern.Invoke()
}
function Get-GridRowCount([string]$AutomationId){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
 $grid=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $pattern=$null
 if(!$grid -or !$grid.TryGetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern,[ref]$pattern)){return 0}
 return $pattern.Current.RowCount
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
 $expand.Expand()
 Start-Sleep -Milliseconds 100
 $optionCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$OptionName)
 $options=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$optionCondition)
 $selection=$null
 foreach($option in $options){if($option.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){break}}
 if(!$selection){throw "Combo option is not selectable: $OptionName"}
 $selection.Select()
 $expand.Collapse()
 Start-Sleep -Milliseconds 250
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
# Accept local-only first-run notice, when present.
Start-Sleep -Milliseconds 700
$nameCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'OK')
$okItems=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$nameCondition)
foreach($ok in $okItems){$invoke=$null;if($ok.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)){$invoke.Invoke();break};if($ok.Current.NativeWindowHandle -ne 0){[HbxDialogNative]::SendMessage([IntPtr]$ok.Current.NativeWindowHandle,0xF5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null;break}}
Start-Sleep -Seconds 3
$windows=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidCondition)
foreach($candidate in $windows){if($candidate.Current.AutomationId -eq 'HyperBoostXMain'){$window=$candidate}}
$statusCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'OperationStatus')
$status=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$statusCondition)
if(!$status){throw 'Main window status not found.'}
$routes=Get-Content -LiteralPath $NavigationCatalog -Raw | ConvertFrom-Json
if($routes.Count -ne 73){throw "Expected 73 reference routes, found $($routes.Count)."}
$results=@()
$searchCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'SearchFeatures')
$search=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$searchCondition)
foreach($route in $routes){
 $page=$route.name
 $search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($page)
 Start-Sleep -Milliseconds 100
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$page)
 $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition)
 $selected=$false
 foreach($item in $all){
  $pattern=$null
  if($item.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern)){$pattern.Select();$selected=$true;break}
 }
 $results += [pscustomobject]@{Page=$page;Selected=$selected}
 if(!$selected){throw "Navigation failed: $page"}
 Start-Sleep -Milliseconds 80
 $titleCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'CurrentPageTitle')
 $pageTitle=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$titleCondition)
 if(!$pageTitle -or $pageTitle.Current.Name -ne $page){throw "Route selection did not load the expected page: $page"}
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
 if($page -in @('Windows Services','Scheduled Tasks')){
  Invoke-ControlById 'ScanButton'
  $statusCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'OperationStatus')
  $deadline=[DateTime]::UtcNow.AddSeconds(30)
  $scanFinished=$false
  while([DateTime]::UtcNow -lt $deadline){
   $scanStatus=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$statusCondition)
   if($scanStatus -and $scanStatus.Current.Name -like '*observasi terbaca.*'){$scanFinished=$true;break}
   Start-Sleep -Milliseconds 150
  }
  if(!$scanFinished){throw "$page diagnostic scan did not finish."}
  $filterCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'ObservationFilter')
  $deadline=[DateTime]::UtcNow.AddSeconds(30)
  $filterControl=$null
  while([DateTime]::UtcNow -lt $deadline){
   $filterControl=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$filterCondition)
   if($filterControl){break};Start-Sleep -Milliseconds 150
  }
  $filterPattern=$null
  if(!$filterControl -or !$filterControl.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern,[ref]$filterPattern)){throw 'Observation filter is unavailable.'}
  $term=if($page -eq 'Windows Services'){'Win32_Service'}else{'MSFT_ScheduledTask'}
  $filterPattern.SetValue($term)
  $deadline=[DateTime]::UtcNow.AddSeconds(30)
  $rowCount=0
  while([DateTime]::UtcNow -lt $deadline){
   $rowCount=Get-GridRowCount 'ObservationFacts'
   if($rowCount -gt 0){break};Start-Sleep -Milliseconds 150
  }
  if($rowCount -le 0){throw "$page scan/filter returned no visible inventory rows."}
  $gridCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'ObservationFacts')
  $grid=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$gridCondition)
  if(!$grid -or !(Select-FirstGridRow $grid)){throw "$page inventory rows could not be selected."}
  $detailCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'FactDetailsText')
  $deadline=[DateTime]::UtcNow.AddSeconds(5)
  $detail=$null
  while([DateTime]::UtcNow -lt $deadline){
   $detail=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$detailCondition)
   if($detail -and $detail.Current.Name -like "*$term*"){break};Start-Sleep -Milliseconds 100
  }
  if(!$detail -or $detail.Current.Name -notlike "*$term*"){throw "$page selected item details were not rendered."}
  $filterPattern.SetValue('')
 }
 if($page -eq 'Dashboard'){$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')}
 Start-Sleep -Milliseconds 150
 if($page -in @('Dashboard','Game Boost Engine','Game Library','DNS & Latency')){
  $slug=$page.ToLowerInvariant() -replace '\s+','-'
  Save-WindowScreenshot (Join-Path $OutputDirectory ($slug+'.png'))
 }
 if($page -eq 'Dashboard'){
  Invoke-ControlById 'ToggleSidebarButton'
  Start-Sleep -Milliseconds 200
  Save-WindowScreenshot (Join-Path $OutputDirectory 'dashboard-compact.png')
  Invoke-ControlById 'ToggleSidebarButton'
  Select-ComboOptionById 'ThemeSelection' 'Light'
  Save-WindowScreenshot (Join-Path $OutputDirectory 'dashboard-light.png')
  Select-ComboOptionById 'ThemeSelection' 'Dark'
 }
}
if($results.Count -ne 73 -or @($results | Where-Object {!$_.Selected}).Count -gt 0){throw 'Not all 73 reference routes were selected by UI Automation.'}
$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Settings')
$settingsCondition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Settings')
$settingsItems=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$settingsCondition)
$settingsSelected=$false
foreach($item in $settingsItems){$pattern=$null;if($item.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$pattern)){$pattern.Select();$settingsSelected=$true;break}}
if(!$settingsSelected){throw 'Settings route could not be restored for the final screenshot.'}
$search.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
Start-Sleep -Milliseconds 150
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'ui-navigation.json') -Encoding UTF8
Save-WindowScreenshot (Join-Path $OutputDirectory 'settings.png')
$window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
if(!$p.WaitForExit(10000)){throw 'Application did not exit cleanly.'}
Write-Output ('UI smoke passed: '+$results.Count+' reference routes; exit code '+$p.ExitCode)
