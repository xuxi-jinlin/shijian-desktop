$ErrorActionPreference='Stop'
$src=Join-Path (Split-Path $PSScriptRoot -Parent) 'desktop'
$out=Join-Path $PSScriptRoot 'desktop-check'
New-Item -Path $out -ItemType Directory -Force | Out-Null
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$base=@('/nologo','/platform:x64','/codepage:65001','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
$media=@('/r:System.Runtime.dll',"/r:$env:WINDIR\System32\WinMetadata\Windows.Media.winmd","/r:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd","/link:$src\lib\Interop.WindowsUIA.dll")
$browser=@('WindowWatcher','WatchPicker','BrowserTabs','BrowserLink','PetTitleSensor')
function Invoke-CompanionCheck([string]$CheckName,[string[]]$Units,[string[]]$Options) {
  $file=Join-Path $out ($CheckName + '.exe')
  $paths=@($Units | ForEach-Object { Join-Path $src ($_+'.cs') })
  & $csc @base @Options "/out:$file" @paths "$PSScriptRoot\$CheckName.cs"
  if($LASTEXITCODE -ne 0){throw "Build failed for $CheckName"}
  & $file
  if($LASTEXITCODE -ne 0){throw "Test failed for $CheckName"}
}
$pic=Join-Path (Split-Path $PSScriptRoot -Parent) 'src\pet-sprites.png'
$art=@("/resource:$pic,pet.png","/resource:$src\pet-extra.png,pet-extra.png","/resource:$src\pet-sky.png,pet-sky.png","/win32icon:$src\pet.ico")
Invoke-CompanionCheck PetHubCheck ($browser+@('PetCapture','PetVision','PetTogether','PetSpeech','PetScene','PetApp','PetWindow','PetArt','PetControls','PetPanel','PetHub','PetEditor','PetChat','PetLinks','PetSystemSensor','PetLocalAI','PetAppSensor','PetProtocol','PetWire')) ($media+$art+@('/r:System.Runtime.InteropServices.WindowsRuntime.dll',"/r:$env:WINDIR\System32\WinMetadata\Windows.Graphics.winmd","/r:$env:WINDIR\System32\WinMetadata\Windows.Storage.winmd","/r:$env:WINDIR\System32\WinMetadata\Windows.Globalization.winmd",'/main:PetHubCheck','/define:CHECK_PREVIEW;CHECK_LOCAL_AI'))
Invoke-CompanionCheck PetTitleCheck $browser ($media+@('/define:CHECK_PREVIEW'))
Invoke-CompanionCheck PetAppSensorCheck @('PetAppSensor') @()
Invoke-CompanionCheck PetSystemCheck @('PetSystemSensor') @()
Invoke-CompanionCheck PetLocalAICheck @('PetLocalAI','PetVision') @('/define:CHECK_LOCAL_AI')
