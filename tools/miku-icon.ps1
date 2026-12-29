# Run with Windows PowerShell -STA. Draw a multiresolution vector monogram.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$root = Split-Path $PSScriptRoot
$images = foreach ($n in 16,20,24,32,40,48,64,96,128,256) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $p = $visual.RenderOpen()
    $p.PushTransform([Windows.Media.ScaleTransform]::new($n / 100.0, $n / 100.0))
    $bg = [Windows.Media.LinearGradientBrush]::new([Windows.Media.Color]'#1B4650',[Windows.Media.Color]'#07151F',75)
    $edge = [Windows.Media.Pen]::new([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#509999'),1.5)
    $p.DrawRoundedRectangle($bg,$edge,[Windows.Rect]::new(3,3,94,94),24,24)
    $fill = [Windows.Media.LinearGradientBrush]::new([Windows.Media.Color]'#98FFEA',[Windows.Media.Color]'#17BBBC',65)
    $p.DrawGeometry($fill,$null,[Windows.Media.Geometry]::Parse('M15,74 L24,26 35,26 50,51 65,26 76,26 85,74 72,74 66,47 50,72 34,47 28,74 Z'))
    $pink = [Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#FF6398')
    $p.DrawGeometry($pink,$null,[Windows.Media.Geometry]::Parse('M44,22 L57,22 50,34 Z'))
    $p.Pop()
    $p.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($n,$n,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer = [IO.MemoryStream]::new()
    $png.Save($buffer)
    [pscustomobject]@{Size=($n % 256); Bytes=$buffer.ToArray()}
    $buffer.Dispose()
}
$ico = [IO.BinaryWriter]::new([IO.File]::Create("$root\assets\miku.ico"))
try {
    $ico.Write([UInt16]0)
    $ico.Write([UInt16]1)
    $ico.Write([UInt16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($img in $images) {
        $ico.Write([byte[]]@($img.Size,$img.Size,0,0))
        $ico.Write([UInt16]1)
        $ico.Write([UInt16]32)
        $ico.Write([int]$img.Bytes.Length)
        $ico.Write([int]$offset)
        $offset += $img.Bytes.Length
    }
    foreach ($img in $images) { $ico.Write([byte[]]$img.Bytes) }
} finally { $ico.Dispose() }
