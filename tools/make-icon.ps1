# Draws src\app.ico: the gear of the settings window on a grey rounded square.
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($s in 16,20,24,32,48,64,128,256) {
    $b = New-Object Drawing.Bitmap $s,$s; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode='AntiAlias'; $g.TextRenderingHint='AntiAliasGridFit'
    $m = $s*0.035; $w = $s-2*$m; $r = $w*0.45; $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($m,$m,$r,$r,180,90); $p.AddArc($m+$w-$r,$m,$r,$r,270,90); $p.AddArc($m+$w-$r,$m+$w-$r,$r,$r,0,90); $p.AddArc($m,$m+$w-$r,$r,$r,90,90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.RectangleF 0,0,$s,$s),([Drawing.Color]::FromArgb(174,174,180)),([Drawing.Color]::FromArgb(99,99,104)),90),$p)
    $f = New-Object Drawing.Font 'Segoe Fluent Icons',($s*0.62),([Drawing.FontStyle]::Regular),([Drawing.GraphicsUnit]::Pixel); $sf = New-Object Drawing.StringFormat ([Drawing.StringFormat]::GenericTypographic); $sf.Alignment='Center'; $sf.LineAlignment='Center'
    $g.DrawString([string][char]0xE713,$f,[Drawing.Brushes]::White,(New-Object Drawing.RectangleF 0,0,$s,$s),$sf); $g.Dispose()
    $ms = New-Object IO.MemoryStream; $b.Save($ms,[Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); ,@($s,$ms.ToArray())
}
$o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o; $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $at = 6+16*$pngs.Count
foreach ($x in $pngs) { $n=[byte]($x[0]%256); $w.Write($n); $w.Write($n); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$x[1].Length); $w.Write([uint32]$at); $at += $x[1].Length }
foreach ($x in $pngs) { $w.Write([byte[]]$x[1]) }
[IO.File]::WriteAllBytes("$PSScriptRoot\..\src\app.ico",$o.ToArray())
