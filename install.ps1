# Puts the built program (build\base, see build.ps1) into E:\MacShell\Program, keeps the previous one in backup\programs and starts it.
# The user's settings and sign-ins are not in that folder and are not touched: %LOCALAPPDATA%\MacShell\app.
$r = $PSScriptRoot; $to = Join-Path (Split-Path $r) 'Program'; $exe = "$to\MacShell.exe"; $data = "$env:LOCALAPPDATA\MacShell\app"
$ErrorActionPreference = 'Stop'; $new = "$r\build\base\MacShell.exe"; $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($new).FileVersion
$log = [IO.File]::ReadAllText("$r\CHANGELOG.md"); if (-not $log.Contains("## $($v -replace '(\.0)+$','')") -and -not $log.Contains("## $($v -replace '\.0$','')")) { throw "CHANGELOG.md says nothing about $v" }
New-Item -ItemType Directory -Force $to | Out-Null
if (Test-Path $exe) {
    $old = "$r\backup\programs\$(Get-Date -Format 'yyyy-MM-dd HH-mm') $([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion)"; New-Item -ItemType Directory -Force $old | Out-Null; Copy-Item $exe $old
    Start-Process $exe '--quit' -Wait
}
Copy-Item $new $to -Force; Copy-Item "$r\docs\friend.txt" "$to\Прочитай меня.txt" -Force; Copy-Item "$r\CHANGELOG.md" "$to\Что нового.txt" -Force
Start-Process explorer.exe $exe; Start-Sleep 9
$p = Get-Process -Id ([int](Get-Content "$data\macshell.pid")); $c = $p.TotalProcessorTime; Start-Sleep 10; $p.Refresh()
"$v from $($p.Path), responding $($p.Responding), cpu 10 s $(($p.TotalProcessorTime-$c).TotalMilliseconds) ms, $([int]($p.PrivateMemorySize64/1MB)) MB"
Get-Content "$data\macshell.log" -Tail 6 -Encoding UTF8
$s = New-Object -ComObject WScript.Shell; foreach ($f in "$([Environment]::GetFolderPath('Startup'))\MacShell.lnk", "$([Environment]::GetFolderPath('Programs'))\Настройки MacShell.lnk") { if (Test-Path $f) { $l = $s.CreateShortcut($f); "$(Split-Path $f -Leaf): $($l.TargetPath) $($l.Arguments)" } }
