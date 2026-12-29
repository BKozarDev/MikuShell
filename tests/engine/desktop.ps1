# Windows PowerShell x64 -STA. No shell, no real desktop, no changes to preferences.
param(
    [string]$Assembly = "$PSScriptRoot\..\..\build\engine\MikuEngine.dll",
    [string]$Output,
    [string]$Video,
    [switch]$Web
)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA' -or ![Environment]::Is64BitProcess) {
    throw 'Run in 64-bit Windows PowerShell with -STA.'
}
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
$instance = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$desktop = $app.GetType('MikuEngine.Desktop',$true)
$box = $app.GetType('MikuEngine.Box',$true)
$screen = $app.GetType('MikuEngine.Screen',$true)
$track = $app.GetType('MikuEngine.Track',$true)
$layer = $app.GetType('MikuEngine.Layer',$true)
$preview = $desktop.GetMethod('Preview',$static)
if ($app.GetReferencedAssemblies().Name -match '^(Mac|Miku)Shell$') { throw 'Unexpected dependency on shell app' }
if ($Output) { New-Item -ItemType Directory -Path $Output -Force | Out-Null }

function Get-MikuFrame([string]$name,[int]$width,[int]$height,[double]$time) {
    $image = $preview.Invoke($null, @($name, $width, $height, $time))
    if (!$image.IsFrozen -or $image.PixelWidth -ne $width -or $image.PixelHeight -ne $height) {
        throw "Invalid bitmap for $name"
    }
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $stream = [IO.MemoryStream]::new()
    try { $png.Save($stream); return ,$stream.ToArray() } finally { $stream.Dispose() }
}
foreach ($name in 'Signal','Mint','Orbit','Portrait') {
    $first = Get-MikuFrame $name 960 540 0
    $later = Get-MikuFrame $name 960 540 4
    $same = [Convert]::ToBase64String($first) -ceq [Convert]::ToBase64String($later)
    if (($name -eq 'Portrait') -ne $same -or $first.Length -lt 3000) { throw "Bad frames for $name" }
    $null = Get-MikuFrame $name 360 640 1
    $null = Get-MikuFrame $name 840 360 1
    if ($Output) { [IO.File]::WriteAllBytes((Join-Path (Resolve-Path -LiteralPath $Output).Path "$name.png"), $first) }
    "OK $name"
}

function Read-MikuField($item,[string]$name) {
    return $item.GetType().GetField($name,$instance).GetValue($item)
}
function Set-MikuField($item,[string]$name,$value) {
    $item.GetType().GetField($name,$instance).SetValue($item,$value)
}
$monitors = [Array]::CreateInstance($screen,2)
$choices = [Array]::CreateInstance($track,2)
foreach ($i in 0,1) {
    $s = [Activator]::CreateInstance($screen,$true)
    $r = [Activator]::CreateInstance($box)
    $r.Left = ($i - 1) * 480
    $r.Right = $i * 480
    $r.Bottom = 270
    Set-MikuField $s 'Device' "Screen$i"
    Set-MikuField $s 'Bounds' $r
    Set-MikuField $s 'Primary' ($i -eq 1)
    $monitors[$i] = $s
    $choices[$i] = [Activator]::CreateInstance($track,$true)
    $choices[$i].Device = "Screen$i"
}
$choices[1].Scene = 'Orbit'
$choices[0].Paused = $true
$makePlan = $desktop.GetMethod('Arrange',$static)
$plans = $makePlan.Invoke($null,@($choices,$monitors))
if ($plans.Length -ne 2 -or (Read-MikuField $plans[1] 'Track').Scene -ne 'Orbit') { throw 'Separate screens' }
$pause = $desktop.GetMethod('ShouldPause',$static)
$covered = [Collections.Generic.HashSet[string]]::new()
if (!$pause.Invoke($null,@($plans[0], $false, $false, $covered)) -or
    $pause.Invoke($null,@($plans[1], $false, $false, $covered))) { throw 'Independent pause' }
if (!$pause.Invoke($null,@($plans[1], $true, $false, $covered)) -or
    !$pause.Invoke($null,@($plans[1], $false, $true, $covered))) { throw 'Lock or energy saver' }
$choices[1].PauseBattery = $false
if ($pause.Invoke($null,@($plans[1], $false, $true, $covered))) { throw 'Ignore energy saver' }
$single = [Array]::CreateInstance($track,1)
$single[0] = [Activator]::CreateInstance($track,$true)
$mirrors = $makePlan.Invoke($null,@($single,$monitors))
if ($mirrors.Length -ne 2 -or (Read-MikuField $mirrors[0] 'Bounds').Left -ne -480) { throw 'Duplicate screens' }
$single[0].Device = '+'
$wide = $makePlan.Invoke($null,@($single,$monitors))[0]
$union = Read-MikuField $wide 'Bounds'
if ($union.Left -ne -480 -or $union.Right -ne 480) { throw 'Virtual coordinates' }
$null = $covered.Add('Screen0')
if ($pause.Invoke($null,@($wide,$false,$false,$covered))) { throw 'Partial overlap' }
$null = $covered.Add('Screen1')
if (!$pause.Invoke($null,@($wide,$false,$false,$covered))) { throw 'All screens covered' }
$dest = $app.GetType('MikuEngine.Scene').GetMethod('Destination',$static)
foreach ($mode in 'Fit','Fill','Stretch') {
    $result = $dest.Invoke($null,@(800.0,600.0,1600.0,900.0,$mode,0.5,0.5))
    if (($mode -eq 'Fit' -and ($result.Width -ne 800 -or $result.Height -ne 450 -or $result.Y -ne 75)) -or
        ($mode -eq 'Stretch' -and ($result.Width -ne 800 -or $result.Height -ne 600)) -or
        ($mode -eq 'Fill' -and ($result.Width -lt 1066 -or $result.Height -ne 600))) { throw "Geometry for $mode" }
}
'OK layouts, pause policies and scaling'

function Wait-MikuDispatcher([int]$ms) {
    $loop = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($ms)
    $timer.Add_Tick({ $timer.Stop(); $loop.Continue = $false })
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($loop)
}

# Simulate both HWND layouts. Never call Desktop.Apply or Win.FindDesktop.
$previousContext = [Threading.SynchronizationContext]::Current
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$params = [Windows.Interop.HwndSourceParameters]::new('Hidden wallpaper test',480,270)
$params.WindowStyle = 0x80000000
$parent = [Windows.Interop.HwndSource]::new($params)
$icons = $null
try {
    $params.WindowStyle = 0x40000000
    $params.ParentWindow = $parent.Handle
    $icons = [Windows.Interop.HwndSource]::new($params)
    $inputs = @('Signal','Orbit')
    if ($Output) { $inputs += (Join-Path (Resolve-Path -LiteralPath $Output).Path 'Signal.png') }
    if ($Video) {
        if ([IO.Path]::GetExtension($Video) -notin '.mp4','.wmv','.mov','.mkv') { throw 'Use a local video' }
        $inputs += (Resolve-Path -LiteralPath $Video).Path
    }
    if ($Web) {
        if (!$Output) { throw '-Web needs an output directory for its synthetic fixture' }
        $fixture = Join-Path (Resolve-Path -LiteralPath $Output).Path ('test-web-' + [Guid]::NewGuid().ToString('N') + '.html')
        [IO.File]::WriteAllText($fixture,'<!doctype html><meta charset="utf-8"><body style="background:#1b7874">Engine test</body>')
        $inputs += $fixture
    }
    $ctor = $layer.GetConstructors($instance)[0]
    foreach ($inputName in $inputs) {
        $isVideo = [IO.Path]::GetExtension($inputName) -in '.mp4','.wmv','.mov','.mkv'
        $isPhoto = [IO.Path]::GetExtension($inputName) -eq '.png'
        $isWeb = [IO.Path]::GetExtension($inputName) -eq '.html'
        $choices[1].Scene = if ($isVideo -or $isPhoto -or $isWeb) { 'Custom' } else { $inputName }
        $choices[1].File = $inputName
        $sibling = if ($inputName -eq 'Signal') { [IntPtr]::Zero } else { $icons.Handle }
        $view = $ctor.Invoke(@($plans[1],$parent.Handle,$sibling,$null))
        try {
            $layer.GetMethod('Start',$instance).Invoke($view,@())
            $surface = Read-MikuField $view 'surface'
            if (($surface -eq [IntPtr]::Zero) -ne ($sibling -eq [IntPtr]::Zero)) {
                throw 'Expected a separate composition layer only under the raised desktop'
            }
            $play = $layer.GetMethod('Playback',$instance)
            $play.Invoke($view,@($false,0))
            if ($isWeb) {
                $webView = Read-MikuField $view 'web'
                $hostHandle = Read-MikuField $view 'surface'
                for ($attempt = 0; $attempt -lt 160 -and !$webView.IsReady -and !$webView.LastError; ++$attempt) {
                    Wait-MikuDispatcher 80
                }
                if (!$webView.IsReady) { throw "WebView2 was not ready. $($webView.LastError)" }
                $play.Invoke($view,@($true,0))
                Wait-MikuDispatcher 150
                $play.Invoke($view,@($false,0))
                Wait-MikuDispatcher 250
                if ($webView.LastError) { throw $webView.LastError }
                $view.Dispose()
                if ($app.GetType('MikuEngine.Win').GetMethod('IsWindow',$static).Invoke($null,@($hostHandle))) {
                    throw 'Web HWND leaked'
                }
                'OK local web under a hidden STATIC host'
                continue
            }
            if ($isPhoto) { Wait-MikuDispatcher 650 }
            if ($isVideo) {
                for ($attempt = 0; $attempt -lt 100 -and !(Read-MikuField $view 'ready'); ++$attempt) {
                    Wait-MikuDispatcher 80
                    if ($layer.GetProperty('Error',$instance).GetValue($view)) { break }
                }
                if (!(Read-MikuField $view 'ready')) { throw 'Native decoder did not open the video' }
                $media = Read-MikuField $view 'video'
                if (!$media.IsMuted) { throw 'Unexpected audio' }
                Wait-MikuDispatcher 300
                if ($media.Position.TotalSeconds -le 0) { throw 'Video did not advance' }
                "OK muted native video $($media.NaturalVideoWidth)x$($media.NaturalVideoHeight)"
            }
            $failure = $layer.GetProperty('Error',$instance).GetValue($view)
            if ($failure) { throw $failure }
            $source = Read-MikuField $view 'source'
            if (!$source.RootVisual -or $source.IsDisposed) { throw 'Invisible renderer' }
            if ($source.UsesPerPixelTransparency -or !(Read-MikuField $view 'shown')) {
                throw 'Opaque wallpaper surface was not shown'
            }
            if ($isPhoto) {
                $visual = $source.RootVisual.Children[0].Children[1]
                if (!$visual.Drawing -or $visual.Drawing.Bounds.IsEmpty) { throw 'Photo did not load' }
            }
            $play.Invoke($view,@($true,0))
            if (Read-MikuField $view 'playing') { throw 'Pause failed' }
        } finally { $view.Dispose() }
        if ($surface -ne [IntPtr]::Zero -and $app.GetType('MikuEngine.Win').GetMethod('IsWindow',$static).Invoke($null,@($surface))) {
            throw 'Wallpaper composition layer leaked'
        }
        if (!$source.IsDisposed) { throw 'Live HWND after Dispose' }
    }
} finally {
    if ($icons) { $icons.Dispose() }
    $parent.Dispose()
    [Threading.SynchronizationContext]::SetSynchronizationContext($previousContext)
}
'OK hidden Win32 hosts and cleanup'
