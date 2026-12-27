# the program as a friend gets it: only the archive's files, no settings. Beside the live copy's place, under build, so shortcuts and cursors stay.
cd /e/MacShell/Project; I=tests/st/in.exe; O=build/shots/t48; mkdir -p $O; rm -rf build/clean; mkdir -p build/clean; unzip -q build/MacShell-1.0.zip MacShell.exe -d build/clean
../Program/MacShell.exe --quit; sleep 2; restore(){ build/clean/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/clean/MacShell.exe --autostart & sleep 14
$I shot,$O/dock.png,300,1330,1960,110,1; $I shot,$O/bar.png,0,0,2560,30,1
build/clean/MacShell.exe --settings & sleep 4; powershell -NoProfile -Command '$s=New-Object -ComObject WScript.Shell; "settings window: " + (@(Get-Process MacShell | ? { $_.MainWindowTitle -like "Настройки*" }).Count); Get-Process MacShell | ? { $_.MainWindowTitle -like "Настройки*" } | % { [void]$_.CloseMainWindow() }'
sleep 1; echo "files made:"; ls build/clean | tr '\n' ' '; echo; grep -c '^dock on\|^bar on\|^notes on\|^start on' build/clean/state.txt; grep -v " on\r*$\| off\r*$" build/clean/state.txt; grep -i "error\|fatal" build/clean/macshell.log | cut -c1-200; echo end
