# Check both sets of settings in memory. Never load a real profile or start a module.
param([Parameter(Mandatory=$true)][string]$Assembly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework,System.Web.Extensions
$module=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
if(![MikuShell.Log]::Test){throw 'Expected isolated test build'}
$cfgType=$module.GetType('MikuShell.Config',$true)
$instance=[Reflection.BindingFlags]'NonPublic,Instance'
$parse=$cfgType.GetMethod('Parse',$instance)
$ids=[MikuShell.Config]::Ids
if(@($ids | Select-Object -Unique).Count -ne $ids.Count){throw 'Duplicate feature ids'}
foreach($id in 'weather','micuse','locuse','snap','startUsed','startRecent','codexLimits','spotKey','wallpapers'){
    if($ids -cnotcontains $id){throw "Feature missing: $id"}
}
$settings=[MikuShell.Config]::new()
$old='{"dock":true,"bar":true,"start":true,"codexLimits":true,"spot":true,"spotKey":false,"wallpapers":false,"updates":"launch"}'
if(!$parse.Invoke($settings,@($old))){throw '1.14.9 profile rejected'}
foreach($id in 'bar','dock','weather','micuse','locuse','snap','codexLimits','spot'){
    if(!$settings.Wanted($id)){throw "Missing after migration: $id"}
}
foreach($id in 'startUsed','startRecent','spotKey','wallpapers'){
    if($settings.Wanted($id)){throw "Unexpected opt-in: $id"}
}
$settings.Set('bar',$false)
foreach($id in 'weather','micuse','locuse','spotKey','codexLimits'){
    if($settings.Wanted($id)){throw "Should depend on top bar: $id"}
}
$disabled=[MikuShell.Config]::new()
$empty='{"bar":false,"spot":false,"dock":false,"weather":true,"micuse":true,"locuse":true,"codexLimits":true,"snap":true,"startUsed":true}'
if(!$parse.Invoke($disabled,@($empty)) -or $disabled.On('spotKey') -or $disabled.On('hot')){throw 'Disabled profile gained shortcuts'}
$values=$cfgType.GetProperty('Values',$instance)
$before=$values.GetValue($settings)
$settings.PlayerModes=$true
if($values.GetValue($settings) -ceq $before){throw 'Player mode did not notify widgets'}
'OK merged feature list, 1.14.9 preferences, opt-ins, disabled profile, player refresh'
