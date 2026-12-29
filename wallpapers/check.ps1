# Off-screen regression check. Run from 64-bit Windows PowerShell 5.1, STA.
# Nothing is attached to Explorer. No custom files or frame-rust are started.
param([Parameter(Mandatory=$true)][string]$Assembly, [string]$Output, [switch]$Synthetic)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$type = $app.GetType('MikuShell.MikuWallpaper')
if (!$type) { $type = $app.GetType('MacShell.MikuWallpaper', $true) }
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$preview = $type.GetMethod('Preview', $flags)
$cli = $type.GetMethod('FrameArguments', $flags)
if ($Output) { New-Item -ItemType Directory -Path $Output -Force | Out-Null }
function Get-WallpaperBytes([string]$Name, [int]$Width, [int]$Height, [double]$Seconds) {
    $image = $preview.Invoke($null, @($Name, $Width, $Height, $Seconds))
    if ($image.PixelWidth -ne $Width -or $image.PixelHeight -ne $Height -or !$image.IsFrozen) {
        throw "Invalid bitmap for $Name"
    }
    $png = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $png.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($image))
    $stream = New-Object System.IO.MemoryStream
    try {
        $png.Save($stream)
        return ,$stream.ToArray()
    } finally { $stream.Dispose() }
}
$names = @('Signal', 'Mint', 'Orbit', 'Portrait')
if ($app.GetManifestResourceNames() -notcontains 'MikuShell.Portrait') { throw 'Missing portrait' }
foreach ($name in $names) {
    $first = Get-WallpaperBytes $name 960 540 0
    $other = Get-WallpaperBytes $name 960 540 4
    $same = [Convert]::ToBase64String($first) -ceq [Convert]::ToBase64String($other)
    if (($name -eq 'Portrait') -ne $same -or $first.Length -lt 3000) { throw "Unexpected frames for $name" }
    if ($Output) { [IO.File]::WriteAllBytes((Join-Path (Resolve-Path $Output).Path "$name.png"), $first) }
    $null = Get-WallpaperBytes $name 360 640 1
    $null = Get-WallpaperBytes $name 840 360 1
    "OK $name"
}
foreach ($bad in @('C:\test.exe', 'https://localhost/page.html', '\\host\video.mp4', 'C:\x.mp4" --unmute "y.mp4', 'C:\a:clip.mp4')) {
    if ($cli.Invoke($null, @($bad))) { throw "Expected rejection: $bad" }
}
if ($cli.Invoke($null, @('C:\my clip.mkv')) -ne 'run-video "C:\my clip.mkv" --mute --scale fill') { throw 'Video arguments' }
if ($cli.Invoke($null, @('C:\my site.HTML')) -ne 'run-web "C:\my site.HTML" --mute --no-interactive --fps 30') { throw 'Web arguments' }
$accepts = $type.GetMethod('Accepts', $flags)
$needs = $type.GetMethod('NeedsFrame', $flags)
foreach ($ext in 'mp4','MOV','wmv','jpg','jpeg','png','bmp','mkv','webm','html','htm','exe','txt') {
    $file = "C:\clip.$ext"
    if ($accepts.Invoke($null, @($file)) -ne ($ext -notin @('exe','txt'))) { throw "Import: $ext" }
    if ($needs.Invoke($null, @($file)) -ne ($ext -in @('mkv','webm','html','htm'))) { throw "Engine: $ext" }
}
'OK frame-rust arguments'
if ($Synthetic) {
    # Both parents stay hidden. Exercise both HWND arrangements without ever
    # looking up the real Progman or altering the desktop window hierarchy.
    $ns = $type.Namespace
    $display = [Activator]::CreateInstance($app.GetType("$ns.MonitorInfo"))
    $bounds = $display.Bounds
    $bounds.Right = 480
    $bounds.Bottom = 270
    $display.Bounds = $bounds
    $source = [System.Windows.Interop.HwndSourceParameters]::new('Test layer', 480, 270)
    $source.WindowStyle = 0x80000000
    $parent = [System.Windows.Interop.HwndSource]::new($source)
    $icons = $null
    try {
        $source.WindowStyle = 0x40000000
        $source.ParentWindow = $parent.Handle
        $icons = [System.Windows.Interop.HwndSource]::new($source)
        $type.GetField('current', $flags).SetValue($null, 'Signal')
        foreach ($after in @([IntPtr]::Zero, $icons.Handle)) {
            $type.GetMethod('Attach', $flags).Invoke($null, @($display, $parent.Handle, $after))
            $surfaces = $type.GetField('screens', $flags).GetValue($null)
            if ($surfaces.Count -ne 1) { throw 'Missing synthetic surface' }
            $child = $surfaces[0].GetType().GetField('Source', [Reflection.BindingFlags]'NonPublic,Instance').GetValue($surfaces[0])
            if (!$child.RootVisual -or $child.IsDisposed) { throw 'Missing visual' }
            $type.GetMethod('Clear', $flags).Invoke($null, @())
            if (!$child.IsDisposed) { throw 'Child was not disposed' }
        }
        'OK hidden Win32 hosts'
    } finally {
        if ($icons) { $icons.Dispose() }
        $parent.Dispose()
    }
}
