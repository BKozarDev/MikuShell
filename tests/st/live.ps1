# the running copy: load over 15 s, sign-ins, cursors
$d="$env:LOCALAPPDATA\MacShell\app"; $p=Get-Process -Id ([int](gc "$d\macshell.pid")); $c=$p.CPU; sleep 15; $p.Refresh(); "cpu 15 s $([int](($p.CPU-$c)*1000)) ms, $([int]($p.PrivateMemorySize64/1MB)) MB, responding $($p.Responding)"
Get-Process MacShell | % { "$($_.Id) $($_.Path)" }; gc "$d\state.txt" | ? { $_ -notmatch ' (on|off)$' }
(gp 'HKCU:\Control Panel\Cursors').Arrow; "files there: $(Test-Path (gp 'HKCU:\Control Panel\Cursors').Arrow), originals: $(Test-Path "$d\cursors\previous.json")"
"signed in: $((gci $d -Recurse -Depth 1 -Filter signed-in).Directory.Name -join ', ')"; gc "$d\macshell.log" -Tail 5 -Encoding UTF8
