param([string]$Screenshots)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Web.Extensions
$exe = Join-Path $root 'build\base\MikuShell.exe'
$app = [Reflection.Assembly]::LoadFrom($exe)
if (![MikuShell.Log]::Test) { throw 'Expected isolated build' }
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$instance = [Reflection.BindingFlags]'NonPublic,Instance'
foreach ($key in 'Chibi','Portrait','DotSkill','UpdateKey','Changes','Guide','LICENSE') {
    if ($app.GetManifestResourceNames() -cnotcontains "MikuShell.$key") { throw "Missing $key" }
}
$release = $app.GetType('MikuShell.UpdateRelease',$true)
if ($release.GetField('Latest',$flags).GetRawConstantValue() -cne 'https://api.github.com/repos/BKozarDev/MikuShell/releases/latest') { throw 'Wrong feed' }
$cfg = New-Object MikuShell.Config
if ($cfg.Scene -cne 'Signal' -or $cfg.Updates -cne 'launch') { throw 'Wrong first launch defaults' }
$cfg.Scene = 'Custom'
$cfg.ScenePaused = $true
$cfg.SceneFps = 30
$cfg.SceneFile = Join-Path $root "assets\test's 01 #100%.mp4"
$cfg.Library.Add($cfg.SceneFile)
$cfg.Library.Add((Join-Path $root 'assets\chibi.png'))
# Isolate the config round trip from any developer settings, even within build/base.
$temp = Join-Path $root ('build\checks-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp) | Out-Null
$dir = $app.GetType('MikuShell.Log').GetField('Dir')
$original = $dir.GetValue($null)
try {
    $dir.SetValue($null,$temp)
    $cfg.Save()
    $copy = [MikuShell.Config]::Load()
    if ($copy.SceneFile -cne $cfg.SceneFile -or $copy.Scene -cne 'Custom' -or !$copy.ScenePaused -or $copy.SceneFps -ne 30 -or $copy.Library.Count -ne 2) { throw 'Gallery settings lost' }
} finally {
    $dir.SetValue($null,$original)
    $file = Join-Path $temp 'settings.json'
    if (Test-Path -LiteralPath $file) { [IO.File]::Delete($file) }
    if (![IO.Directory]::GetFileSystemEntries($temp).Length) { [IO.Directory]::Delete($temp) }
}
'OK update channel, assets and gallery round trip'
$thumb = $app.GetType('MikuShell.MikuThumbnail').GetMethod('Load',$flags)
$p = $thumb.Invoke($null,@([string](Join-Path $root 'assets\portrait.png'),352,198))
if (!$p.IsFrozen -or $p.PixelWidth -ne 352 -or $p.PixelHeight -ne 198) { throw 'Thumbnail failure' }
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
Test-MikuPage 10 'Gallery'
Test-MikuPage 11 'Companion'
Test-MikuPage 0 'Dock' 765 590
Test-MikuPage 4 'Theme'
Test-MikuPage 8 'Updates'
$window.Close()
