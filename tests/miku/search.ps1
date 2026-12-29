# Windows PowerShell -STA. Never synthesize keystrokes or activate a window.
param([Parameter(Mandatory=$true)][string]$Assembly,[switch]$CheckDesktop)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$module=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$type=$module.GetType('MikuShell.SearchShortcut',$true)
$static=[Reflection.BindingFlags]'Static,NonPublic'
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
$game=$type.GetMethod('Game',$static)
$free=$type.GetMethod('Free',$static)
$cfg=[MikuShell.Config]::new()
if(!$cfg.Wanted('spotKey')){throw 'shortcut should start enabled'}
$cfg.Set('spot',$false)
if($cfg.Wanted('spotKey')){throw 'shortcut active without search'}
$cfg.Set('spot',$true);$cfg.Set('bar',$false)
if($cfg.Wanted('spotKey')){throw 'shortcut active without bar'}
$cfg.Set('bar',$true);$cfg.Set('spotKey',$false)
if(!$cfg.Wanted('spot') -or $cfg.Wanted('spotKey')){throw 'shortcut must be independently switchable'}
foreach($class in 'UnrealWindow','UnityWndClass','Valve001','LWJGL') {
    if(!$game.Invoke($null,@($class))){throw 'game class ignored'}
}
foreach($class in 'Notepad','Chrome_WidgetWin_1','WorkerW','CabinetWClass') {
    if($game.Invoke($null,@($class))){throw 'ordinary window incorrectly classified'}
}
$infoType=$module.GetType('MikuShell.LookNative+GUITHREADINFO',$true)
$full=[MikuShell.RECT]::new()
$full.Left=-2560;$full.Right=5120;$full.Bottom=1440
$one=[MikuShell.RECT]::new()
$one.Right=2560;$one.Bottom=1440
$info=[Activator]::CreateInstance($infoType)
$info.Flags=1
$info.Focus=[IntPtr]3
$info.Caret=[IntPtr]5
if(!$free.Invoke($null,@($info,$full,$full))){throw 'normal caret should not block'}
if($free.Invoke($null,@($info,$one,$full))){throw 'clipped cursor'}
foreach($value in 2,4,8,16,19){
    $info.Flags=$value
    if($free.Invoke($null,@($info,$full,$full))){throw "GUI mode $value"}
}
$info.Flags=0
foreach($field in 'MenuOwner','MoveSize','Capture'){
    $info.$field=[IntPtr]42
    if($free.Invoke($null,@($info,$full,$full))){throw $field}
    $info.$field=[IntPtr]::Zero
}
'OK search module dependencies, editor, game classes, mouse capture, menus, clipping across three monitors'
if(!$CheckDesktop){return}
if(![MikuShell.Log]::Test){throw 'Only run the desktop check in a build directory'}
$owner=[Activator]::CreateInstance($type,$true)
$second=[Activator]::CreateInstance($type,$true)
$reg=$type.GetField('registered',$instance)
try{
    $owner.Start()
    $screen=$type.GetMethod('Target',$instance).Invoke($owner,@())
    if(!$screen){throw 'Desktop is busy, no eligible foreground screen'}
    if(!$reg.GetValue($owner)){throw 'Shortcut unavailable'}
    $second.Start()
    if($reg.GetValue($second)){throw 'Conflicting registration'}
    $owner.Stop()
    if($reg.GetValue($owner)){throw 'Failed to release shortcut'}
    $type.GetField('lastFailure',$instance).SetValue($second,([Environment]::TickCount-6000))
    $type.GetMethod('Refresh',$instance).Invoke($second,@())
    if(!$reg.GetValue($second)){throw 'Failed to recover after conflict'}
    'OK native Alt+Space ownership, refusal of duplicate registration, release, recovery'
}finally{$second.Stop();$owner.Stop()}
