# Windows PowerShell x64 -STA. Build the gallery offscreen in an isolated
# library. Never start the renderer, attach a window or touch the live profile.
param([string]$Assembly = "$PSScriptRoot\..\..\build\engine\MikuEngine.dll")
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA' -or ![Environment]::Is64BitProcess) {
    throw 'Run in 64-bit Windows PowerShell with -STA.'
}
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Web.Extensions
$dll = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public,DeclaredOnly'
$display = $dll.GetType('MikuEngine.Display',$true)
$gallery = $dll.GetType('MikuEngine.GalleryPage',$true)
$dir = Join-Path (Split-Path $dll.Location) ('monitors-' + [Guid]::NewGuid().ToString('N'))
[MikuEngine.Wallpapers]::Initialize($dir,$null)
$file = Join-Path $dir 'library.json'

# Windows enumerates the primary first. Physically these are 3, 2, 1.
function New-TestMonitor([int]$number,[int]$left) {
    $screen = [Activator]::CreateInstance($display,$true)
    $screen.Device = "\\.\DISPLAY$number"
    $screen.Left = $left
    $screen.Width = 2560
    $screen.Height = 1440
    $screen.Primary = $number -eq 2
    return $screen
}
$left = New-TestMonitor 3 -2560
$center = New-TestMonitor 2 0
$right = New-TestMonitor 1 2560
$screens = [Array]::CreateInstance($display,3)
$screens[0] = $center
$screens[1] = $right
$screens[2] = $left
function Invoke-GalleryMethod([string]$method) {
    return $gallery.GetMethod($method,$flags).Invoke($page,$args)
}
function Get-GalleryField([string]$name) {
    return $gallery.GetField($name,$flags).GetValue($page)
}
function Set-TestDisplays($list) {
    $gallery.GetField('displays',$flags).SetValue($page,$list)
    Invoke-GalleryMethod Paint
}
function Assert-TestWallpapers([string]$expected) {
    $now = [DateTime]::UtcNow.Ticks
    $actual = foreach ($d in $left,$center,$right) { Invoke-GalleryMethod ShownOn $d $now }
    if (($actual -join ',') -cne $expected) { throw "Expected $expected, got $actual" }
}
function Assert-TestOrder {
    $body = Get-GalleryField body
    $cards = foreach ($element in $body.Children) {
        if ($element -isnot [Windows.Controls.Border]) { continue }
        foreach ($group in $element.Child.Children) {
            if ($group -is [Windows.Controls.Primitives.UniformGrid]) {
                foreach ($button in $group.Children) { [regex]::Match($button.ToolTip,'\d+').Value }
            }
        }
    }
    if (($cards -join ',') -cne '3,2,1') { throw "Invalid physical monitor order or numbering $cards" }
}

$page = [MikuEngine.Wallpapers]::Gallery($dir,$false)
Set-TestDisplays $screens
Assert-TestOrder
Invoke-GalleryMethod Select 'Orbit'
Assert-TestWallpapers 'Orbit,Orbit,Orbit'
Invoke-GalleryMethod ChooseScreen $left
if ((Get-GalleryField data).Mode -ne 'Separate' -or (Get-GalleryField device) -ne $left.Device) {
    throw 'Single click must select the left monitor in separate mode'
}
Assert-TestWallpapers 'Orbit,Orbit,Orbit'
Invoke-GalleryMethod Select 'Mint'
Invoke-GalleryMethod Queue 'Signal'
Invoke-GalleryMethod Queue 'Mint'
Invoke-GalleryMethod ChooseScreen $right
Invoke-GalleryMethod Select 'Portrait'
Assert-TestWallpapers 'Mint,Orbit,Portrait'
foreach ($tab in 1,2,0) {
    $gallery.GetField('tab',$flags).SetValue($page,$tab)
    Invoke-GalleryMethod Paint
    Assert-TestOrder
    if ((Get-GalleryField device) -ne $right.Device) { throw 'Lost selection when switching tabs' }
}
Invoke-GalleryMethod ChooseScreen $center
Invoke-GalleryMethod Select 'Signal'
Assert-TestWallpapers 'Mint,Signal,Portrait'

# Reopen with inverted enumeration and a different theme, then unplug the
# chosen display. View-only changes must not rewrite the saved assignments.
$saved = [IO.File]::ReadAllText($file)
$page = [MikuEngine.Wallpapers]::Gallery($dir,$true)
[Array]::Reverse($screens)
Set-TestDisplays $screens
Assert-TestOrder
Assert-TestWallpapers 'Mint,Signal,Portrait'
$library = Get-GalleryField data
if (($library.Get($left.Device).Queue -join ',') -cne 'Signal,Mint' -or
    $library.Get($center.Device).Queue.Count -or $library.Get($right.Device).Queue.Count) {
    throw 'Playlist shared between displays'
}
Invoke-GalleryMethod ChooseScreen $right
$pair = [Array]::CreateInstance($display,2)
$pair[0] = $left
$pair[1] = $center
Set-TestDisplays $pair
if ((Get-GalleryField device) -ne $center.Device) { throw 'Missing monitor did not select primary' }
Set-TestDisplays $screens
Assert-TestWallpapers 'Mint,Signal,Portrait'
if ([IO.File]::ReadAllText($file) -cne $saved) { throw 'Selection modified existing assignments' }

# Declining the proposed merge by choosing a monitor preserves all choices.
Invoke-GalleryMethod Share 'Mirror' $false
if ((Get-GalleryField pendingMode) -ne 'Mirror' -or [IO.File]::ReadAllText($file) -cne $saved) {
    throw 'Different backgrounds merged without confirmation'
}
Invoke-GalleryMethod ChooseScreen $left
if (Get-GalleryField pendingMode) { throw 'Pending merge survived new selection' }
Assert-TestWallpapers 'Mint,Signal,Portrait'
Invoke-GalleryMethod Share 'Span' $false
if ((Get-GalleryField pendingMode) -ne 'Span') { throw 'Missing panorama confirmation' }
Invoke-GalleryMethod Share 'Span' $true
if ((Get-GalleryField device) -ne '+') { throw 'Panorama target' }
Assert-TestWallpapers 'Mint,Mint,Mint'
Invoke-GalleryMethod Select 'Orbit'
Invoke-GalleryMethod ChooseScreen $right
Assert-TestWallpapers 'Orbit,Orbit,Orbit'
$library = Get-GalleryField data
if ([object]::ReferenceEquals($library.Get($left.Device).Queue,$library.Get($right.Device).Queue) -or
    $library.Get($right.Device).Queue.Count -ne 2) { throw 'Shared playlist not copied independently' }
Invoke-GalleryMethod Share 'Mirror' $false
if ((Get-GalleryField device) -ne '*' -or (Get-GalleryField pendingMode)) {
    throw 'Identical assignments should merge without confirmation'
}
Invoke-GalleryMethod Select 'Signal'
Assert-TestWallpapers 'Signal,Signal,Signal'
'OK monitor order 3/2/1, independent wallpapers and playlists, persistence, hotplug, guarded mirror and span'

# The 32:9 fixture is shown on two 16:9 screens. The centre of the video
# must land exactly on the adjoining edges without a repeated column.
$frameType=$dll.GetType('MikuEngine.Framing',$true)
$slotA=[Activator]::CreateInstance($frameType,$true)
$slotA.Mode='Stretch'
$slotA.Width=200
$slotA.X=50
$slotB=$slotA.Copy()
$slotB.X=-50
$matrix=$frameType.GetMethod('Matrix',$flags)
$a=$matrix.Invoke($slotA,@(2560.0,1440.0))
$b=$matrix.Invoke($slotB,@(2560.0,1440.0))
if ($a.M11 -ne 2 -or $b.M11 -ne 2 -or $a.M22 -ne 1 -or $a.OffsetX -ne 0 -or $b.OffsetX -ne -2560) {
    throw 'The half-frame geometry is wrong'
}
$slotB.Height=130; $slotB.Y=-24
$b=$matrix.Invoke($slotB,@(1000.0,1000.0))
if ($b.M22 -ne 1.3 -or [Math]::Abs($b.OffsetY+390) -gt .001) { throw 'Offset should follow independent scale' }
$slotB.Width=999; $slotB.Height=0; $slotB.Y=150; $slotB.X=-500
$slotB.Normalize()
if($slotB.Width -ne 300 -or $slotB.Height -ne 10 -or $slotB.X -ne -100 -or $slotB.Y -ne 100){throw 'Clamp'}
Invoke-GalleryMethod ChooseScreen $right
$model=Get-GalleryField data
$model.Get($left.Device).Frames['Signal']=$slotA
$model.Get($left.Device).Volume=23
$copy=$model.Get($left.Device).Copy()
$copy.Frames['Signal'].Width=33
if($model.Get($left.Device).FrameFor('Signal').Width -ne 200 -or $model.Get($right.Device).FrameFor('Signal').Width -ne 100) {
    throw 'Frame settings leaked between screens'
}
$config=[Web.Script.Serialization.JavaScriptSerializer]::new()
[IO.File]::WriteAllText($file,$config.Serialize($model))
$page=[MikuEngine.Wallpapers]::Gallery($dir,$false)
Set-TestDisplays $screens
Invoke-GalleryMethod ChooseScreen $left
Invoke-GalleryMethod Select 'Orbit'
if((Get-GalleryField data).Get($left.Device).FrameFor('Orbit').Width -ne 100){throw 'Frame changed another wallpaper'}
Invoke-GalleryMethod Select 'Signal'
$gallery.GetField('tab',$flags).SetValue($page,2)
Invoke-GalleryMethod Paint
$sound=Get-GalleryField soundLevel
if($sound.Value -ne 23){throw 'Saved volume was lost'}
$sound.Value=17
Invoke-GalleryMethod FlushVolume
if((Get-GalleryField soundLevel) -ne $sound){throw 'Rebuilt slider mid-drag'}
$page=[MikuEngine.Wallpapers]::Gallery($dir,$false)
Set-TestDisplays $screens
$model=Get-GalleryField data
if($model.Get($left.Device).Volume -ne 17 -or $model.Get($right.Device).Volume -ne 0 -or
    $model.Get($left.Device).FrameFor('Signal').X -ne 50){throw 'Per-monitor settings did not persist'}
'OK 32:9 split, independent resize and offsets, per-file crop, volume slider and persistence'

# The side panel is part of the gallery and updates the existing screen
# without a separate window. Exercise the real bindings on an isolated model.
$item=[Activator]::CreateInstance($dll.GetType('MikuEngine.Item',$true))
$item.File=Join-Path $dir 'wide test.mp4'
[IO.File]::WriteAllBytes($item.File,[byte[]]@(1,2,3))
$item.Kind='Video'
$item.Title='Wide test'
$model.Items.Add($item)
[IO.File]::WriteAllText($file,$config.Serialize($model))
$page=[MikuEngine.Wallpapers]::Gallery($dir,$false)
Set-TestDisplays $screens
Invoke-GalleryMethod ChooseScreen $right
Invoke-GalleryMethod Select $item.File
$panel=Get-GalleryField inspector
if($panel.Visibility -ne 'Visible' -or !(Get-GalleryField soundLevel)) {throw 'No inline video settings'}
$bars=@(foreach($row in $panel.Content.Children) {
    if ($row -is [Windows.Controls.DockPanel]) {
        foreach ($control in $row.Children) {
            if($control -is [Windows.Controls.Slider] -and $control -ne (Get-GalleryField soundLevel)) { $control }
        }
    }
})
if($bars.Count -ne 4){throw 'Missing width, height or pan control'}
$bars[0].Value=142; $bars[1].Value=87; $bars[2].Value=-33; $bars[3].Value=12
(Get-GalleryField soundLevel).Value=27
Invoke-GalleryMethod ChooseScreen $left
$page=[MikuEngine.Wallpapers]::Gallery($dir,$false)
$model=Get-GalleryField data
$savedFrame=$model.Get($right.Device).FrameFor($item.File)
if($savedFrame.Width -ne 142 -or $savedFrame.Height -ne 87 -or $savedFrame.X -ne -33 -or
    $savedFrame.Y -ne 12 -or $model.Get($right.Device).Volume -ne 27 -or
    $model.Get($left.Device).FrameFor($item.File).Width -ne 100) { throw 'Inline edits did not persist for the target monitor' }
'OK inline video inspector, four live controls, volume and monitor switching'

# Personal collections use the original file IDs. Filtering should not touch
# assignments or playlists. A missing sidecar cannot count as audible.
$oldItem=$model.Find($item.File)
$oldItem.Miku=$true
$oldItem.Audio=$false
$oldItem.Ambience='rain'
$photo=[Activator]::CreateInstance($dll.GetType('MikuEngine.Item',$true))
$photo.File=Join-Path $dir 'cover.png'
$photo.Kind='Image';$photo.Title='Still';$photo.Miku=$true
$model.Items.Add($photo)
$saved=$config.Serialize($model)
[IO.File]::WriteAllText($file,$saved)
$page=[MikuEngine.Wallpapers]::Gallery($dir,$false)
Set-TestDisplays $screens
if((Get-GalleryField tab) -ne 3){throw 'Missing collection'}
$matchItem=$gallery.GetMethod('Matches',[Reflection.BindingFlags]'Static,NonPublic')
if($matchItem.Invoke($null,@($oldItem,3))){throw 'Missing MP3 marked audible'}
$soundDir=[IO.Directory]::CreateDirectory((Join-Path $dir 'sounds'))
[IO.File]::WriteAllBytes((Join-Path $soundDir.FullName 'rain.mp3'),[byte[]]@(1,2,3))
foreach($index in 0,1,2,3,4) {
    $gallery.GetField('mikuFilter',$flags).SetValue($page,$index)
    Invoke-GalleryMethod Paint
    if($matchItem.Invoke($null,@($oldItem,$index)) -ne ($index -in 0,1,3) -or
       $matchItem.Invoke($null,@($photo,$index)) -ne ($index -in 0,2,4)){throw 'Invalid media filter'}
}
if([IO.File]::ReadAllText($file) -cne $saved){throw 'Filter modified settings'}
'OK collection filters, optional sound and non-destructive browsing'
