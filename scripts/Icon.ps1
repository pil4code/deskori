# Render the original switch mark into the sizes used by Windows and MSIX.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = Join-Path (Split-Path -Parent $PSScriptRoot) 'assets'
[IO.Directory]::CreateDirectory($assets) | Out-Null
function New-RoundedPath([float]$x, [float]$y, [float]$width, [float]$height, [float]$radius) {
    $s = $radius * 2
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($x, $y, $s, $s, 180, 90)
    $path.AddArc(($x+$width-$s), $y, $s, $s, 270, 90)
    $path.AddArc(($x+$width-$s), ($y+$height-$s), $s, $s, 0, 90)
    $path.AddArc($x, ($y+$height-$s), $s, $s, 90, 90)
    $path.CloseFigure()
    return $path
}
function New-MarkBytes([int]$size) {
    $bmp = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.ScaleTransform(($size/100.0), ($size/100.0))
    $base = New-RoundedPath 1 1 98 98 25
    $a = New-RoundedPath 18 21 64 24 12
    $b = New-RoundedPath 18 55 64 24 12
    $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.PointF]::new(4,4), [Drawing.PointF]::new(94,94), [Drawing.Color]::FromArgb(145,182,255), [Drawing.Color]::FromArgb(100,58,234))
    $dark = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(61,43,146))
    $lavender = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(106,83,225))
    $g.FillPath($gradient, $base)
    $g.FillPath([Drawing.Brushes]::White,$a)
    $g.FillEllipse($lavender, 62,25,16,16)
    $g.FillPath($dark,$b)
    $g.FillEllipse([Drawing.Brushes]::White,22,59,16,16)
    $memory = [IO.MemoryStream]::new()
    $bmp.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
    $data = $memory.ToArray()
    foreach ($resource in @($gradient,$dark,$lavender,$base,$a,$b,$g,$bmp,$memory)) { $resource.Dispose() }
    return ,$data
}
$sizes = @(16,20,24,32,40,48,64,128,256)
$pngs = @{}
foreach ($s in $sizes) { $pngs[$s] = New-MarkBytes $s }
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $assets 'Switchboard.ico')))
$writer.Write([int16]0)
$writer.Write([int16]1)
$writer.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    $writer.Write([byte]($s % 256))
    $writer.Write([byte]($s % 256))
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]32)
    $writer.Write([int32]$pngs[$s].Length)
    $writer.Write([int32]$offset)
    $offset += $pngs[$s].Length
}
foreach ($s in $sizes) { $writer.Write([byte[]]$pngs[$s]) }
$writer.Dispose()
foreach ($s in @(44,50,150,256)) {
    [IO.File]::WriteAllBytes((Join-Path $assets "Logo$s.png"), (New-MarkBytes $s))
}
