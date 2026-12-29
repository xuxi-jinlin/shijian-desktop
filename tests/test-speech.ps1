$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot -Parent
$src=Join-Path $base desktop
$voice=Join-Path $src 'release\voice'
$out=Join-Path $PSScriptRoot 'desktop-check'
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$flags=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/define:CHECK_PREVIEW;SPEECH_TEST;VISION_TEST')
& $csc @flags "/r:$voice\sherpa-onnx.dll" "/r:$voice\NAudio.dll" "/out:$voice\VoiceFixture.exe" "$src\VoiceHost.cs" "$src\NaturalVoice.cs"
if($LASTEXITCODE){throw 'Voice fixture compile error'}
try {
    $units=@('PetVision','PetSpeech','PetTogether','PetScene','PetApp','PetWindow','PetArt','PetControls','PetPanel','PetHub','PetEditor','PetChat','PetLinks','PetSystemSensor','PetLocalAI','PetAppSensor','PetProtocol','PetWire','PetTitleSensor','WindowWatcher','WatchPicker','BrowserTabs','BrowserLink')
    $files=@($units|ForEach-Object {Join-Path $src ($_+'.cs')})
    $refs=@('/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Runtime.dll',"/r:$env:WINDIR\System32\WinMetadata\Windows.Media.winmd","/r:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd","/link:$src\lib\Interop.WindowsUIA.dll")
    $art=@("/resource:$base\src\pet-sprites.png,pet.png","/resource:$src\pet-extra.png,pet-extra.png","/resource:$src\pet-sky.png,pet-sky.png","/win32icon:$src\pet.ico")
    & $csc @flags @refs @art /main:PetSpeechCheck "/out:$out\PetSpeechCheck.exe" @files "$PSScriptRoot\PetSpeechCheck.cs"
    if($LASTEXITCODE){throw 'Screen fixture compile error'}
    & "$out\PetSpeechCheck.exe"
    if($LASTEXITCODE){throw "Voice test failed: $LASTEXITCODE"}
} finally {
    if(Test-Path -LiteralPath "$voice\VoiceFixture.exe"){Remove-Item -LiteralPath "$voice\VoiceFixture.exe" -Force}
}
