param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot 'voice-deps'
$dest=Join-Path $Destination 'voice'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
foreach($file in @('lib\net35\NAudio.dll','lib\net45\sherpa-onnx.dll','runtimes\win-x64\native\onnxruntime.dll','runtimes\win-x64\native\sherpa-onnx-c-api.dll','silero_vad.onnx','Apache-2.0.txt','NAUDIO-LICENSE.txt','SILERO-LICENSE.txt','ORT-LICENSE.txt')){
    Copy-Item -LiteralPath (Join-Path $assets $file) -Destination $dest -Force
}
$asr=Join-Path $dest 'asr'
New-Item -ItemType Directory -Path $asr -Force|Out-Null
foreach($file in @('LICENSE','model.int8.onnx','tokens.txt')){
    $source=Join-Path $assets "asr\$file"
    $target=Join-Path $asr $file
    if((Test-Path -LiteralPath $source) -and (!(Test-Path -LiteralPath $target) -or (Get-Item $source).LastWriteTimeUtc -ne (Get-Item $target).LastWriteTimeUtc)){
        Copy-Item -LiteralPath $source -Destination $target -Force
    }
}
$studio=Join-Path $dest 'studio'
New-Item -ItemType Directory -Path $studio -Force|Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'studio_voice.py') -Destination $studio -Force
$profile=Join-Path $PSScriptRoot 'voice-profile'
foreach($file in @('dialogue.wav','reference.txt')){
    Copy-Item -LiteralPath (Join-Path $profile $file) -Destination $studio -Force
}
if(Test-Path -LiteralPath (Join-Path $profile 'alarm.wav')){
    Copy-Item -LiteralPath (Join-Path $profile 'alarm.wav') -Destination $studio -Force
}
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $compiler /nologo /optimize+ /platform:x64 /codepage:65001 "/r:$dest\sherpa-onnx.dll" "/r:$dest\NAudio.dll" "/out:$dest\PetVoiceHost.exe" "$PSScriptRoot\VoiceHost.cs" "$PSScriptRoot\NaturalVoice.cs"
if($LASTEXITCODE){throw 'Voice host compilation failed'}
