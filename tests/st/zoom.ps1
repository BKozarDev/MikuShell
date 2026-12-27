param($i,$o,[int]$x,[int]$y,[int]$w,[int]$h,[int]$k)
Add-Type -AssemblyName System.Drawing; $s=New-Object Drawing.Bitmap $i; $d=New-Object Drawing.Bitmap ($w*$k),($h*$k); $g=[Drawing.Graphics]::FromImage($d); $g.InterpolationMode='NearestNeighbor'; $g.PixelOffsetMode='Half'; $g.DrawImage($s,(New-Object Drawing.Rectangle 0,0,($w*$k),($h*$k)),$x,$y,$w,$h,'Pixel'); $d.Save($o)
