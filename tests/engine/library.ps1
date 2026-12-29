# No Explorer or live profile. Use the public migration entry point, then
# inspect state and advance the playlist with a deterministic clock.
param([string]$Assembly = "$PSScriptRoot\..\..\build\engine\MikuEngine.dll")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework,System.Web.Extensions
$dll = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
if ($dll.GetReferencedAssemblies().Name -match '^(MikuShell|MacShell)$') { throw 'Shell dependency' }
$dir = Join-Path (Split-Path $dll.Location) ('check-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$legacy = Join-Path $dir 'settings.json'
$type = $dll.GetType('MikuEngine.Store',$true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$store = $type.GetConstructors($flags)[0].Invoke(@([string]$dir))
$load = $type.GetMethod('Load',$flags)
$photo = Join-Path $dir "100% space's #1.png"
$html = Join-Path $dir 'scene.html'
$raw = @{scene='Custom'; scenePaused=$true; sceneFps=30; sceneFile=[Uri]::EscapeDataString($photo)
    library=([Uri]::EscapeDataString($html)+'|'+[Uri]::EscapeDataString($photo))} | ConvertTo-Json
[IO.File]::WriteAllText($legacy,'{')
$failed=$false
try { [MikuEngine.Wallpapers]::Initialize($dir,$legacy) } catch { $failed=$true }
if (!$failed -or (Test-Path "$dir\library.json")) { throw 'Migration should be retryable' }
[IO.File]::WriteAllText("$legacy.bak",$raw)
[MikuEngine.Wallpapers]::Initialize($dir,$legacy)
$v = $load.Invoke($store,@())
if ($v.Default.Choice -cne $photo -or !$v.Default.Paused -or $v.Default.Fps -ne 30 -or $v.Items.Count -ne 2) { throw 'Legacy migration' }
if ($v.Find($html).Trusted) { throw 'Migrated untrusted web project' }
[IO.File]::WriteAllText($legacy,'{"scene":"Off"}')
[MikuEngine.Wallpapers]::Initialize($dir,$legacy)
if (!$load.Invoke($store,@()).Enabled) { throw 'Re-imported old settings' }
[MikuEngine.Wallpapers]::Initialize("$dir\off",$legacy)
if ((Get-Content "$dir\off\library.json" -Raw | ConvertFrom-Json).Enabled) { throw 'Did not migrate Off' }
'OK migration, corrupt profile retry, backup, web trust and idempotence'
$s = $v.Default
$s.Select('Signal')
$s.Queue.Add('Signal')
$s.Queue.Add('Mint')
$s.Queue.Add($photo)
$time = [DateTime]::UtcNow.Ticks
$minute = [TimeSpan]::TicksPerMinute
$s.Rotate(1,$time)
if ($s.At($time+$minute) -cne 'Mint') { throw 'Rotation' }
$s.Pause($time+$minute)
if ($s.At($time+2*$minute) -cne 'Mint') { throw 'Pause' }
$s.Pause($time+2*$minute)
$s.Next($time+2*$minute)
if ($s.At($time+2*$minute) -cne $photo) { throw 'Resume and next' }
if ($s.At($time+3*$minute) -cne 'Signal') { throw 'Wrap' }
$v.Trial='Orbit'; $v.TrialDevice='*'; $v.Until=$time+$minute
if (!$v.Trying('*',$time) -or $v.Trying('+',$time) -or $v.Trying('*',$time+$minute)) { throw 'Preview expiration' }
$other = $v.Edit('test-display')
$other.Queue.Clear()
$other.Select('Orbit')
if ($v.Get('test-display').Choice -ne 'Orbit' -or $s.Queue.Count -ne 3) { throw 'Monitor isolation' }
$v.Remove($photo)
if ($s.Queue.Count -ne 2 -or $v.Find($photo)) { throw 'Removed entry retained' }
'OK rotation, manual pause, next, trial expiration, monitor overrides and removal'
