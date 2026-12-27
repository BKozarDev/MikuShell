# hides the account name and photo in the pictures of the menu before anybody else sees them
Add-Type -AssemblyName System.Drawing
foreach($t in 'dark','light'){ $p="E:\MacShell\Project\build\astra\shots\$t-menu.png"; $s=[Drawing.Image]::FromFile($p); $b=New-Object Drawing.Bitmap $s; $s.Dispose(); $g=[Drawing.Graphics]::FromImage($b)
 $c=$b.GetPixel(420,781); $br=New-Object Drawing.SolidBrush $c; $g.FillRectangle($br,106,762,240,38)
 $g.FillEllipse([Drawing.Brushes]::Gray,110,765,32,32); $k=if($t -eq 'dark'){[Drawing.Brushes]::White}else{[Drawing.Brushes]::Black}
 $g.DrawString('User Name',(New-Object Drawing.Font 'Segoe UI',10),$k,150,771); $g.Dispose(); $b.Save($p); $b.Dispose() }
