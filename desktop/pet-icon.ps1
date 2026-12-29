# Reuse the original sitting pose. All frames contain full alpha PNGs.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sheetPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\pet-sprites.png'
$destination = Join-Path $PSScriptRoot 'pet.ico'
$sizes = @(16,24,32,48,64,128,256)
$frames = [System.Collections.Generic.List[byte[]]]::new()

function New-PetIconFrame([System.Drawing.Bitmap]$Sheet, [int]$Size) {
    $format = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
    $master = [System.Drawing.Bitmap]::new(768,768,$format)
    $graphics = [System.Drawing.Graphics]::FromImage($master)
    $clip = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $area = [System.Drawing.Rectangle]::new(0,0,768,768)
    $fill = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        $area,[System.Drawing.Color]::FromArgb(156,133,228),
        [System.Drawing.Color]::FromArgb(61,43,116),75.0)
    $output = [System.Drawing.Bitmap]::new($Size,$Size,$format)
    $down = [System.Drawing.Graphics]::FromImage($output)
    $png = [System.IO.MemoryStream]::new()
    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $clip.AddArc(12,12,389,389,180,90)
        $clip.AddArc(367,12,389,389,270,90)
        $clip.AddArc(367,367,389,389,0,90)
        $clip.AddArc(12,367,389,389,90,90)
        $clip.CloseFigure()
        $graphics.SetClip($clip)
        $graphics.FillRectangle($fill,$area)
        # Icons near the clock have less room. Keep the eyes recognizable at 16px.
        $crop = if ($Size -le 24) { [System.Drawing.Rectangle]::new(106,36,430,430) }
                else { [System.Drawing.Rectangle]::new(85,0,478,478) }
        $graphics.DrawImage($Sheet,$area,$crop,[System.Drawing.GraphicsUnit]::Pixel)
        $graphics.ResetClip()
        $down.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $down.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $down.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $down.DrawImage($master,[System.Drawing.Rectangle]::new(0,0,$Size,$Size),$area,[System.Drawing.GraphicsUnit]::Pixel)
        $output.Save($png,[System.Drawing.Imaging.ImageFormat]::Png)
        return ,$png.ToArray()
    } finally {
        $png.Dispose()
        $down.Dispose()
        $output.Dispose()
        $fill.Dispose()
        $clip.Dispose()
        $graphics.Dispose()
        $master.Dispose()
    }
}

$source = [System.Drawing.Bitmap]::new($sheetPath)
try {
    foreach ($size in $sizes) {
        $frames.Add((New-PetIconFrame -Sheet $source -Size $size))
    }
} finally { $source.Dispose() }
$data = [System.IO.MemoryStream]::new()
$writer = [System.IO.BinaryWriter]::new($data)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16*$sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $dim = [byte]($sizes[$i] % 256)
        $writer.Write($dim)
        $writer.Write($dim)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
    $writer.Flush()
    [System.IO.File]::WriteAllBytes($destination,$data.ToArray())
} finally {
    $writer.Dispose()
    $data.Dispose()
}
