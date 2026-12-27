param([string]$c,[int]$ms=6000)
$d='E:\MacShell\Project\build\all'; Remove-Item "$d\out.txt" -EA 0; [IO.File]::WriteAllText("$d\c.tmp",$c); Move-Item "$d\c.tmp" "$d\cmd.txt" -Force; $w=[Diagnostics.Stopwatch]::StartNew(); while(!(Test-Path "$d\out.txt") -and $w.ElapsedMilliseconds -lt $ms){Start-Sleep -m 20}; [Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-Content "$d\out.txt" -Encoding UTF8
