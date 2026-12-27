# Runs install-cursors.ps1 and uninstall-cursors.ps1 against an in-memory registry. Reads the real one, never writes to it.
# -Work: an empty folder for temporary files.
param([Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$key = 'Control Panel\Cursors'
New-Item -ItemType Directory -Force $Work | Out-Null
Copy-Item (Join-Path $PSScriptRoot '..\..\cursors\*') $Work -Include *.cur, *.ani
$backup = Join-Path $Work 'previous.json'
if (Test-Path $backup) { throw "$Work is not empty" }
$fake = Join-Path $Work 'fake-registry.ps1'
@'
function Read-CursorValue($Key, $Name) { if ($global:Reg.ContainsKey($Key) -and $global:Reg[$Key].ContainsKey($Name)) { $global:Reg[$Key][$Name] } }
function Write-CursorValue($Key, $Name, $Kind, $Data) {
    if ($global:FailAt -eq $Name) { throw "simulated failure at $Name" }
    if (-not $global:Reg.ContainsKey($Key)) { $global:Reg[$Key] = @{} }
    $global:Reg[$Key][$Name] = [pscustomobject]@{ Kind = $Kind; Data = $Data }
}
function Remove-CursorValue($Key, $Name) { if ($global:Reg.ContainsKey($Key)) { $global:Reg[$Key].Remove($Name) } }
function Test-CursorKey($Key) { $global:Reg.ContainsKey($Key) }
function Remove-EmptyCursorKey($Key) { if ($global:Reg.ContainsKey($Key) -and $global:Reg[$Key].Count -eq 0) { $global:Reg.Remove($Key) } }
function Update-SystemCursors { $global:Applied++ }
'@ | Out-File $fake -Encoding utf8

function Get-Dump { foreach ($k in $global:Reg.Keys | Sort-Object) { "[$k]"; foreach ($n in $global:Reg[$k].Keys | Sort-Object) { $v = $global:Reg[$k][$n]; "$n|$($v.Kind)|$($v.Data.GetType().Name)|$($v.Data -join ';')" } } }
function Assert($cond, $msg) { if (-not $cond) { throw "TEST FAILED: $msg" }; "ok  $msg" }
function Install { & "$PSScriptRoot\install-cursors.ps1" -CursorDir $Work -Backend $fake | Out-Null }
function Uninstall { & "$PSScriptRoot\uninstall-cursors.ps1" -CursorDir $Work -Backend $fake | Out-Null }
function Same($a, $b) { ($a -join "`n") -ceq ($b -join "`n") }

function Test-RoundTrip($label) {
    $before = Get-Dump; $global:Applied = 0
    Install
    $on = Get-Dump; $json = [IO.File]::ReadAllText($backup)
    Assert ($global:Reg[$key]['Arrow'].Data -eq (Join-Path $Work 'Arrow.cur') -and $global:Reg[$key][''].Data -eq 'macOS (MacShell)') "${label}: installed"
    Assert (($global:Reg["$key\Schemes"]['macOS (MacShell)'].Data -split ',').Count -eq 17) "${label}: scheme has 17 paths"
    Install
    Assert ((Same $on (Get-Dump)) -and $json -ceq [IO.File]::ReadAllText($backup)) "${label}: second install changes nothing, backup kept"
    $global:FailAt = 'IBeam'
    try { Uninstall; $failed = $false } catch { $failed = $true }
    $global:FailAt = $null
    Assert ($failed -and (Test-Path $backup)) "${label}: interrupted uninstall keeps the backup"
    Uninstall
    Assert ((Same $before (Get-Dump)) -and -not (Test-Path $backup)) "${label}: uninstall restores every value and kind"
    $n = $global:Applied; Uninstall
    Assert ((Same $before (Get-Dump)) -and $global:Applied -eq $n) "${label}: second uninstall changes nothing"
}

# 1. The present state of this PC, read through the real backend
. (Join-Path $PSScriptRoot 'cursor-registry.ps1')
$global:Reg = @{ $key = @{} }
foreach ($n in [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($key).GetValueNames()) { $global:Reg[$key][$n] = Read-CursorValue $key $n }
if (Test-CursorKey "$key\Schemes") { $global:Reg["$key\Schemes"] = @{} }
Test-RoundTrip 'this PC'

# 2. Unexpanded paths, other schemes, odd kinds, missing values
$global:Reg = @{ $key = @{}; "$key\Schemes" = @{ Mine = [pscustomobject]@{ Kind = 'String'; Data = 'a,b' } } }
$global:Reg[$key]['Arrow'] = [pscustomobject]@{ Kind = 'ExpandString'; Data = '%SystemRoot%\cursors\aero_arrow.cur' }
$global:Reg[$key]['Hand'] = [pscustomobject]@{ Kind = 'Binary'; Data = [byte[]](7) }
$global:Reg[$key]['Help'] = [pscustomobject]@{ Kind = 'MultiString'; Data = [string[]]('one') }
$global:Reg[$key]['IBeam'] = [pscustomobject]@{ Kind = 'String'; Data = '' }
Test-RoundTrip 'mixed kinds'

# 3. A lost backup must not be replaced by our own values
Install; Remove-Item $backup; $state = Get-Dump
try { Install; $refused = $false } catch { $refused = $true }
Assert ($refused -and (Same $state (Get-Dump)) -and -not (Test-Path $backup)) 'install refuses when the backup is lost'
'All install tests passed; the real registry was only read.'
