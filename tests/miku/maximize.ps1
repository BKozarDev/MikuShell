# Pure geometry tests. No window handles, desktop changes or application profiles.
param([Parameter(Mandatory=$true)][string]$Assembly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$module=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
if(![MikuShell.Log]::Test){throw 'Expected isolated test build'}
$target=$module.GetType('MikuShell.Under',$true).GetMethod('MaximizedTarget',[Reflection.BindingFlags]'NonPublic,Static')
if(!$target){throw 'Missing Under.MaximizedTarget'}

function New-FrameRect([int]$Left,[int]$Top,[int]$Right,[int]$Bottom){
    $r=[MikuShell.RECT]::new()
    $r.Left=$Left; $r.Top=$Top; $r.Right=$Right; $r.Bottom=$Bottom
    return $r
}
function Assert-FrameTarget([string]$Name,[long]$Style,$Outer,$Frame,$Expected=$null){
    $actual=$target.Invoke($null,@($Style,$Outer.PSObject.BaseObject,$Frame.PSObject.BaseObject,$monitor))
    if($null -eq $Expected){
        if($null -ne $actual){throw "$Name should have been left alone"}
        return
    }
    if($null -eq $actual){throw "$Name was not corrected"}
    foreach($edge in 'Left','Top','Right','Bottom'){
        if($actual.$edge -ne $Expected.$edge){throw "$Name $edge expected $($Expected.$edge), got $($actual.$edge)"}
    }
}

$monitor=[MikuShell.MonitorInfo]::new()
$monitor.Scale=1
$monitor.Bounds=New-FrameRect 0 0 2560 1440
$monitor.Work=New-FrameRect 0 28 2560 1440
# Keep the high bit positive in both Windows PowerShell and PowerShell 7.
$telegram=[Convert]::ToInt64('97CF0000',16)
$outer=New-FrameRect -8 328 2568 1784
$visible=New-FrameRect 0 336 2560 1776
$expected=New-FrameRect -8 20 2568 1448
Assert-FrameTarget 'Telegram Desktop' $telegram $outer $visible $expected
Assert-FrameTarget 'Second pass' $telegram $expected $monitor.Work
Assert-FrameTarget 'Restored window' ($telegram - 0x01000000) $outer $visible
Assert-FrameTarget 'Child window' ($telegram -bor 0x40000000) $outer $visible
Assert-FrameTarget 'Borderless game' ([Convert]::ToInt64('91000000',16)) $visible $visible
Assert-FrameTarget 'Full screen' $telegram (New-FrameRect -8 -8 2568 1448) $monitor.Bounds
Assert-FrameTarget 'Small window' $telegram (New-FrameRect -8 328 808 944) (New-FrameRect 0 336 800 936)
Assert-FrameTarget 'Stale DWM frame during animation' $telegram $expected $visible
Assert-FrameTarget 'Rounding tolerance' $telegram (New-FrameRect -8 21 2568 1449) (New-FrameRect 0 29 2560 1441)

# Negative screen coordinates, custom frame (no invisible top border).
$monitor.Bounds=New-FrameRect -2560 0 0 1440
$monitor.Work=New-FrameRect -2560 28 0 1440
Assert-FrameTarget 'Left display' 0x15CF0000 (New-FrameRect -2567 336 7 1755) (New-FrameRect -2560 336 0 1748) (New-FrameRect -2567 28 7 1447)

# A large displacement, side gaps, a scaled bar and a visible Dock.
$monitor.Scale=1.5
$monitor.Bounds=New-FrameRect 2560 0 5120 1440
$monitor.Work=New-FrameRect 2572 54 5108 1332
Assert-FrameTarget 'Scaled right display' $telegram (New-FrameRect 2548 420 5132 1884) (New-FrameRect 2560 432 5120 1872) (New-FrameRect 2560 42 5120 1344)
'OK maximized window bounds, three monitors, invisible borders, scaling and exclusions'
