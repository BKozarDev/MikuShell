# Puts the built program (build\base, see build.ps1) into a sibling MikuShell-Portable folder, keeps the previous one in backup\programs and starts it.
# The user's settings and sign-ins are not in that folder and are not touched: %LOCALAPPDATA%\MikuShell\app.
# The watchdog can hold the old image briefly after --quit returns. Stage a
# full copy first and retry only the replacement, leaving the original intact.
function Install-MikuShellBinary {
    param([string]$Source, [string]$Destination)
    $pending = $Destination + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    [IO.File]::Copy($Source, $pending)
    try {
        if (!(Test-Path -LiteralPath $Destination)) {
            [IO.File]::Move($pending, $Destination)
            return
        }
        for ($attempt = 0; ; $attempt++) {
            try {
                [IO.File]::Replace($pending, $Destination, [System.Management.Automation.Language.NullString]::Value)
                return
            } catch [IO.IOException], [UnauthorizedAccessException] {
                if ($attempt -ge 35 -or !(Test-Path -LiteralPath $pending)) { throw }
                Start-Sleep -Milliseconds 200
            }
        }
    } finally {
        if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending -ErrorAction SilentlyContinue }
    }
}
$r = $PSScriptRoot; $to = Join-Path (Split-Path $r) 'MikuShell-Portable'; $exe = "$to\MikuShell.exe"; $data = "$env:LOCALAPPDATA\MikuShell\app"
$ErrorActionPreference = 'Stop'; $new = "$r\build\base\MikuShell.exe"; $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($new).FileVersion
$log = [IO.File]::ReadAllText("$r\docs\miku-changes.md"); if (-not $log.Contains("## $($v -replace '(\.0){1,2}$', '') ")) { throw "CHANGELOG.md says nothing about $v" }
New-Item -ItemType Directory -Force $to | Out-Null
if (Test-Path $exe) {
    $old = "$r\backup\programs\$(Get-Date -Format 'yyyy-MM-dd HH-mm-ss') $([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion)"
    New-Item -ItemType Directory -Path $old | Out-Null
    foreach ($file in 'MikuShell.exe', 'LICENSE.txt', 'Прочитай меня.txt', 'Что нового.txt') {
        if (Test-Path -LiteralPath "$to\$file") { Copy-Item -LiteralPath "$to\$file" -Destination $old }
    }
    $quit = Start-Process $exe '--quit' -WindowStyle Hidden -Wait -PassThru
    if ($quit.ExitCode -ne 0) { throw "MikuShell could not restore the taskbar. The previous files are in $old" }
}
Copy-Item -LiteralPath "$r\LICENSE" -Destination "$to\LICENSE.txt" -Force
Install-MikuShellBinary -Source $new -Destination $exe
Copy-Item "$r\docs\miku-guide.txt" "$to\Прочитай меня.txt" -Force; Copy-Item "$r\docs\miku-changes.md" "$to\Что нового.txt" -Force
Start-Process -FilePath explorer.exe -ArgumentList $exe -WindowStyle Hidden; Start-Sleep 9
$p = Get-Process -Id ([int](Get-Content "$data\mikushell.pid")); $c = $p.TotalProcessorTime; Start-Sleep 10; $p.Refresh()
"$v from $($p.Path), responding $($p.Responding), cpu 10 s $(($p.TotalProcessorTime-$c).TotalMilliseconds) ms, $([int]($p.PrivateMemorySize64/1MB)) MB"
Get-Content "$data\mikushell.log" -Tail 6 -Encoding UTF8
$s = New-Object -ComObject WScript.Shell; foreach ($f in "$([Environment]::GetFolderPath('Startup'))\MikuShell.lnk", "$([Environment]::GetFolderPath('Programs'))\Настройки MikuShell.lnk") { if (Test-Path $f) { $l = $s.CreateShortcut($f); "$(Split-Path $f -Leaf): $($l.TargetPath) $($l.Arguments)" } }
