param([string]$Screenshots, [switch]$Lite)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Web.Extensions
$exe = if ($Lite) { Join-Path $root 'build\lite\MikuShell.exe' } else { Join-Path $root 'build\base\MikuShell.exe' }
$app = [Reflection.Assembly]::LoadFrom($exe)
if (![MikuShell.Log]::Test) { throw 'Expected isolated build' }
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$instance = [Reflection.BindingFlags]'NonPublic,Instance'
foreach ($key in 'Chibi','DotSkill','UpdateKey','Changes','Guide','LICENSE') {
    if ($app.GetManifestResourceNames() -cnotcontains "MikuShell.$key") { throw "Missing $key" }
}
if (($app.GetManifestResourceNames() -ccontains 'MikuEngine.dll') -eq [bool]$Lite) { throw 'Unexpected module configuration' }
$release = $app.GetType('MikuShell.UpdateRelease',$true)
if ($release.GetField('Latest',$flags).GetRawConstantValue() -cne 'https://api.github.com/repos/BKozarDev/MikuShell/releases/latest') { throw 'Wrong feed' }
if ((New-Object MikuShell.Config).Updates -cne 'launch') { throw 'Wrong updater default' }
if ($app.GetReferencedAssemblies().Name -contains 'MikuEngine') { throw 'Cannot require a sibling DLL' }
'OK product channel and optional engine'
if ($Screenshots) { [IO.Directory]::CreateDirectory($Screenshots) | Out-Null }
$context = New-Object Windows.Application
$context.ShutdownMode = 'OnExplicitShutdown'
$window = [MikuShell.SettingsWindow]::new([Action]{})
$show = $window.GetType().GetMethod('Show',$instance,$null,[type[]]@([int]),$null)
function Test-MikuPage([int]$Index,[string]$Name,[int]$W=968,[int]$H=690) {
    $show.Invoke($window,@($Index))
    $content = $window.Content
    $content.Background = $window.Background
    $content.Measure([Windows.Size]::new($W,$H))
    $content.Arrange([Windows.Rect]::new(0,0,$W,$H))
    $content.UpdateLayout()
    $image = [Windows.Media.Imaging.RenderTargetBitmap]::new($W,$H,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($content)
    $enc = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $buf = [IO.MemoryStream]::new()
    try {
        $enc.Save($buf)
        if ($buf.Length -lt 7000) { throw "Empty page $Name" }
        if ($Screenshots) { [IO.File]::WriteAllBytes((Join-Path $Screenshots "$Name.png"),$buf.ToArray()) }
    } finally { $buf.Dispose() }
    "OK page $Name"
}
if (!$Lite) {
Test-MikuPage 10 'Gallery'
$owner = $window.GetType().GetField('page',$instance).GetValue($window)
$gallery = $owner.Children[0]
if ($gallery.GetType().FullName -cne 'MikuEngine.GalleryPage') { throw 'Gallery did not load' }
foreach ($index in 1,2) {
    $gallery.GetType().GetField('tab',$instance).SetValue($gallery,$index)
    $gallery.GetType().GetMethod('Paint',$instance).Invoke($gallery,@())
    Test-MikuPage 10 @('Gallery','Playlist','Displays')[$index]
}
}
Test-MikuPage 11 'Companion'
# Decode a synthetic two-frame sheet in memory. No actual companion is started.
$sprite = $app.GetType('MikuShell.MikuCompanion',$true)
$encode = [Windows.Media.Imaging.PngBitmapEncoder]::new()
$sheet = [Windows.Media.Imaging.BitmapSource]::Create(32,16,96,96,[Windows.Media.PixelFormats]::Pbgra32,$null,[byte[]]::new(2048),128)
$encode.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($sheet))
$stream=[IO.MemoryStream]::new()
try {
    $encode.Save($stream)
    $strip = $sprite.GetMethod('ReadStrip',$flags).Invoke($null,(,$stream.ToArray()))
    if ($strip.Count -ne 2 -or $strip[1].PixelWidth -ne 16 -or !$strip[0].IsFrozen) { throw 'Sprite decode failed' }
} finally { $stream.Dispose() }
'OK sprite import'
$set=$sprite.GetMethod('Set',$flags)
$read=$sprite.GetMethod('Enabled',$flags)
try {
    foreach ($key in 'walk','prank') { $set.Invoke($null,@($key,$true)) }
    $sprite.GetMethod('Seat',$flags).Invoke($null,@())
    if (!$read.Invoke($null,@('chair')) -or $read.Invoke($null,@('prank')) -or $read.Invoke($null,@('walk'))) { throw 'Chair must stop all play' }
    $view=$sprite.GetMethod('PetView',$flags).Invoke($null,@())
    if ($view.Children.Count -ne 2) { throw 'Missing chair' }
} finally { foreach ($key in 'walk','prank','chair') { $set.Invoke($null,@($key,$false)) } }
'OK stop and seat'
Test-MikuPage 0 'Dock' 765 590
Test-MikuPage 4 'Theme'
Test-MikuPage 8 'Updates'
$window.Close()
