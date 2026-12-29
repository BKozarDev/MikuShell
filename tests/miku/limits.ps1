# Windows PowerShell -STA. Synthetic inputs only unless opted into a live read.
param([string]$Assembly="$PSScriptRoot\..\..\build\base\MikuShell.exe",[switch]$Live)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Web.Extensions,WindowsBase,PresentationCore,PresentationFramework
$dll=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$type=$dll.GetType('MikuShell.CodexLimits',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$json=[Web.Script.Serialization.JavaScriptSerializer]::new()
function Read-TestLimits([string]$text) {
    $record=$json.DeserializeObject($text)
    $type.GetMethod('Parse',$flags).Invoke($null,@($record))
}
$cfg=[MikuShell.Config]::new()
if($cfg.Wanted('codexLimits')){throw 'Should be opt-in'}
$cfg.Set('codexLimits',$true)
if(!$cfg.Wanted('codexLimits')){throw 'Enable'}
$cfg.Set('bar',$false)
if($cfg.Wanted('codexLimits')){throw 'Bar dependency'}
$both=@(Read-TestLimits '{"rateLimits":{"primary":{"usedPercent":90}},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":22,"windowDurationMins":300},"secondary":{"usedPercent":58,"windowDurationMins":10080,"resetsAt":1950000000}}}}')
if($both.Count -ne 2 -or $both[0].Left -ne 78 -or $both[1].Left -ne 42 -or $both[1].Reset -ne 1950000000){throw 'Wrong bucket or remaining amount'}
$week=@(Read-TestLimits '{"rateLimits":{"primary":{"usedPercent":0,"windowDurationMins":10080},"secondary":null}}')
if($week.Count -ne 1 -or $week[0].Left -ne 100 -or $week[0].Minutes -ne 10080){throw 'Weekly only'}
$clamped=@(Read-TestLimits '{"rateLimits":{"primary":{"usedPercent":114},"secondary":{"usedPercent":-5}}}')
if($clamped[0].Left -ne 0 -or $clamped[1].Left -ne 100){throw 'Clamp'}
foreach($empty in '{}','{"rateLimits":{"primary":{"usedPercent":null}}}','{"rateLimits":{"limitId":"other","primary":{"usedPercent":3}}}','{"rateLimits":{"secondary":{"usedPercent":"?"}}}') {
    if(@(Read-TestLimits $empty).Count -ne 0){throw 'Missing limits must remain unknown'}
}
$ctx=[Threading.CancellationTokenSource]::new()
$ctx.Cancel()
try {
    $type.GetMethod("Read",$flags).Invoke($null,@($ctx.Token))
    throw 'Cancellation not honored'
}catch [System.Management.Automation.MethodInvocationException]{
    if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw 'Cancellation should precede client discovery'}
}finally{$ctx.Dispose()}
'OK opt-in, bar dependency, multiple periods, single period, missing data, clamping, cancellation'
if($Live) {
    $rows=$type.GetMethod("Read",$flags).Invoke($null,@([Threading.CancellationToken]::None))
    if(!$rows -or !$rows.Length){throw 'No available periods'}
    foreach($row in $rows) {
        $row.GetType().GetMethod('Describe',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($row,@())
    }
}
