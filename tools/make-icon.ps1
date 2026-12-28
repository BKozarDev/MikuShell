# Package the approved transparent artwork as a multi-resolution Windows icon.
# Run from any folder with PowerShell on Windows. No external image utilities required.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore
$source = (Resolve-Path -LiteralPath "$PSScriptRoot\..\docs\images\macshell.png").Path
$pngs = foreach ($size in 16,20,24,28,32,36,40,44,48,56,64,72,96,128,256) {
    $image = [Windows.Media.Imaging.BitmapImage]::new()
    $image.BeginInit()
    $image.CacheOption = 'OnLoad'
    $image.DecodePixelWidth = $size
    $image.UriSource = [Uri]::new($source)
    $image.EndInit()
    if ($image.PixelHeight -ne $size -or $image.PixelWidth -ne $size) { throw "Expected square artwork at $size px" }
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $stream = [IO.MemoryStream]::new()
    try {
        $encoder.Save($stream)
        [pscustomobject]@{ Side = [byte]($size % 256); Data = $stream.ToArray() }
    } finally { $stream.Dispose() }
}
$ico = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($ico)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$pngs.Count)
    $offset = 6 + 16 * $pngs.Count
    foreach ($entry in $pngs) {
        $writer.Write($entry.Side)
        $writer.Write($entry.Side)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$entry.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $entry.Data.Length
    }
    foreach ($entry in $pngs) { $writer.Write([byte[]]$entry.Data) }
    [IO.File]::WriteAllBytes("$PSScriptRoot\..\src\app.ico", $ico.ToArray())
} finally { $writer.Dispose(); $ico.Dispose() }
