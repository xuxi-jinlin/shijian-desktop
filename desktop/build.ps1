param([switch]$TestBuild,[switch]$Stage,[switch]$WithVoice)
$ErrorActionPreference='Stop'
$base = Split-Path -Path $PSScriptRoot -Parent
$dest = if ($TestBuild) { Join-Path $base 'tests\desktop-check' } elseif ($Stage) { Join-Path $base 'desktop\release' } else { Join-Path $base '桌面版' }
New-Item -ItemType Directory -Path $dest -Force | Out-Null
& node (Join-Path $base 'build.cjs') --desktop
if ($LASTEXITCODE -ne 0) { throw '无法生成本地界面。' }
foreach($script in @('chime.cjs','pet-tune.cjs')){
    & node (Join-Path $PSScriptRoot $script)
    if($LASTEXITCODE){throw "Cannot build $script"}
}
$lib=Join-Path $PSScriptRoot 'lib'
New-Item -ItemType Directory -Path $lib -Force | Out-Null
$package=Join-Path $lib 'WebView2.nupkg'
if(!(Test-Path -LiteralPath $package)){
    Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3124.44/microsoft.web.webview2.1.0.3124.44.nupkg' -OutFile $package
}
if((Get-FileHash -Algorithm SHA256 -LiteralPath $package).Hash -ne '31D61A59A5D5AE2EF5DCB9F175B626C1D64218217F879701EC73ED8FD74B65AE'){
    throw 'WebView2 package checksum mismatch. Check desktop\lib\WebView2.nupkg.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot 'lib\WebView2.nupkg'))
try {
    foreach ($name in @('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.WinForms.dll','runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt','NOTICE.txt')) {
        $entry = $archive.GetEntry($name)
        $outPath = Join-Path $dest $entry.Name
        if (!(Test-Path -LiteralPath $outPath)) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$outPath,$false)
        }
    }
} finally { $archive.Dispose() }
Add-Type -AssemblyName System.Drawing
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$interop=Join-Path $PSScriptRoot 'lib\Interop.WindowsUIA.dll'
if (!(Test-Path -LiteralPath $interop)) {
    $oldTemp=$env:TEMP
    $oldTmp=$env:TMP
    Push-Location (Join-Path $PSScriptRoot 'lib')
    try {
        $env:TEMP=$env:TMP=(Get-Location).Path
        & $compiler /nologo /platform:x64 /out:UiaInterop.exe ..\UiaInterop.cs
        if ($LASTEXITCODE -ne 0) {throw '无法生成 Windows 辅助功能接口工具。'}
        & .\UiaInterop.exe
        if ($LASTEXITCODE -ne 0) {throw '无法读取 Windows 辅助功能接口。'}
    } finally { Pop-Location; $env:TEMP=$oldTemp; $env:TMP=$oldTmp }
}
$iconPath = Join-Path $PSScriptRoot 'clock.ico'
$bitmap = [System.Drawing.Bitmap]::new(128,128)
$draw = [System.Drawing.Graphics]::FromImage($bitmap)
$draw.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$shape = [System.Drawing.Drawing2D.GraphicsPath]::new()
$shape.AddArc(0,0,74,74,180,90)
$shape.AddArc(53,0,74,74,270,90)
$shape.AddArc(53,53,74,74,0,90)
$shape.AddArc(0,53,74,74,90,90)
$shape.CloseFigure()
$fill = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(20,126,108))
$draw.FillPath($fill,$shape)
$pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White,9)
$pen.StartCap = $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$draw.DrawArc($pen,26,26,74,74,1,300)
$draw.DrawLine($pen,63,42,63,65)
$draw.DrawLine($pen,63,65,79,75)
$draw.FillEllipse([System.Drawing.Brushes]::Wheat,87,19,20,20)
$draw.Dispose()
$shape.Dispose()
$fill.Dispose()
$pen.Dispose()
$icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
$stream=[IO.File]::Create($iconPath)
try { $icon.Save($stream) } finally { $stream.Dispose(); $icon.Dispose(); $bitmap.Dispose() }
$inputs = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll',
    "/reference:$dest\Microsoft.Web.WebView2.Core.dll","/reference:$dest\Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$PSScriptRoot\full.wav,alert.wav","/resource:$PSScriptRoot\sample.wav,sample.wav",
    "/resource:$PSScriptRoot\interface.html,interface.html","/resource:$base\src\pet-sprites.png,pet.png",
    "/win32manifest:$PSScriptRoot\dpi.manifest","/win32icon:$iconPath",
    "/link:$interop","/resource:$PSScriptRoot\tab-helper.html,tab-helper.html",
    "$PSScriptRoot\Program.cs","$PSScriptRoot\ReminderCard.cs","$PSScriptRoot\PetClient.cs","$PSScriptRoot\PetWire.cs","$PSScriptRoot\PetProtocol.cs","$PSScriptRoot\WindowWatcher.cs",
    "$PSScriptRoot\BrowserTabs.cs","$PSScriptRoot\WatchPicker.cs","$PSScriptRoot\BrowserLink.cs")
if ($TestBuild) {
    $inputs = @('/define:CHECK_PREVIEW',"/out:$dest\Check.exe") + $inputs + @("$base\tests\DesktopCheck.cs")
} else { $inputs = @("/out:$dest\时笺.exe") + $inputs }
& $compiler @inputs
if ($LASTEXITCODE -ne 0) { throw "编译失败 ($LASTEXITCODE)" }
& (Join-Path $PSScriptRoot 'pet-icon.ps1')
& node (Join-Path $PSScriptRoot 'pet-helper.cjs')
if ($LASTEXITCODE -ne 0) { throw '无法生成桌宠的标签选择页。' }
$petInputs = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll',
    "/resource:$base\src\pet-sprites.png,pet.png","/win32manifest:$PSScriptRoot\pet.manifest",
    "/resource:$PSScriptRoot\pet-extra.png,pet-extra.png","/resource:$PSScriptRoot\pet-sky.png,pet-sky.png",
    "/resource:$PSScriptRoot\pet-tune.wav,pet-tune.wav","$PSScriptRoot\PetArt.cs","$PSScriptRoot\PetControls.cs",
    "/win32icon:$PSScriptRoot\pet.ico","$PSScriptRoot\PetApp.cs","$PSScriptRoot\PetPanel.cs",
    '/reference:System.Runtime.dll',"/reference:$env:WINDIR\System32\WinMetadata\Windows.Media.winmd","/reference:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd",
    "/link:$interop","/resource:$PSScriptRoot\pet-tab-helper.html,tab-helper.html",
    "$PSScriptRoot\WindowWatcher.cs","$PSScriptRoot\WatchPicker.cs","$PSScriptRoot\BrowserTabs.cs","$PSScriptRoot\BrowserLink.cs",
    "$PSScriptRoot\PetAppSensor.cs","$PSScriptRoot\PetTitleSensor.cs","$PSScriptRoot\PetSystemSensor.cs","$PSScriptRoot\PetLocalAI.cs",
    "$PSScriptRoot\PetLinks.cs","$PSScriptRoot\PetHub.cs","$PSScriptRoot\PetEditor.cs","$PSScriptRoot\PetChat.cs",
    "$PSScriptRoot\PetWire.cs","$PSScriptRoot\PetProtocol.cs","$PSScriptRoot\PetWindow.cs","$PSScriptRoot\PetCapture.cs",
    "$PSScriptRoot\PetVision.cs","$PSScriptRoot\PetTogether.cs","$PSScriptRoot\PetSpeech.cs","$PSScriptRoot\PetScene.cs",'/reference:System.Runtime.InteropServices.WindowsRuntime.dll',
    "/reference:$env:WINDIR\System32\WinMetadata\Windows.Graphics.winmd","/reference:$env:WINDIR\System32\WinMetadata\Windows.Storage.winmd",
    "/reference:$env:WINDIR\System32\WinMetadata\Windows.Globalization.winmd")
if ($TestBuild) { $petInputs = @('/define:CHECK_PREVIEW',"/out:$dest\PetCheck.exe") + $petInputs }
else { $petInputs = @("/out:$dest\小铃.exe") + $petInputs }
& $compiler @petInputs
if ($LASTEXITCODE -ne 0) { throw "桌宠编译失败 ($LASTEXITCODE)" }
if (!$TestBuild) {
    if($WithVoice){ & (Join-Path $PSScriptRoot 'build-voice.ps1') -Destination $dest }
    $files = @('时笺.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','LICENSE.txt','NOTICE.txt','使用说明.txt','小铃.exe','小铃使用说明.txt')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '使用说明.txt') -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '小铃使用说明.txt') -Destination $dest -Force
    Compress-Archive -LiteralPath (Join-Path $dest '小铃.exe'),(Join-Path $dest '小铃使用说明.txt') -DestinationPath (Join-Path $base '小铃独立版.zip') -Force
    $paths = @($files | ForEach-Object { Join-Path $dest $_ })
    Compress-Archive -LiteralPath $paths -DestinationPath (Join-Path $base '时笺桌面版.zip') -Force
}
Get-ChildItem -LiteralPath $dest -Filter '*.exe' | Select-Object FullName,Length
