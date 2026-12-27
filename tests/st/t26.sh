cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe
../Program/MacShell.exe --quit; sleep 2
restore(){ build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/all/MacShell.exe --only bar,dock,start,pad & sleep 9
echo "== desktop"; st "st dock"; $I key,91 wait,600; st "st dock"; $I key,91 wait,500; st "st dock"
echo "== full screen"; tests/st/f.exe 75 & sleep 2; $I move,1280,500 act,"MT full" wait,1500 front; st "st dock"
$I key,91 wait,700 front shot,tests/st/full-open.png,0,0,2560,1440,0.5; st "st dock"
$I key,91 wait,500 front shot,tests/st/full-closed.png,0,0,2560,1440,0.25; st "st dock"
echo "== 10 fast"; $I key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,150 key,91 wait,600 front; st "st dock"
echo "== esc"; $I key,91 wait,600 key,27 wait,500 front; st "st dock"
echo "== press on the dock edge keeps it, then it goes"; $I key,91 wait,600 move,1280,1400 down wait,300; st "st dock"; $I move,1280,700 up wait,900 front; st "st dock"
echo "== key press lost: Start of Windows must be replaced"; st "st hook off"; $I act,"MT full" wait,300 key,91 wait,1500 front shot,tests/st/lost.png,0,0,2560,1440,0.5; st "st dock"; $I key,27 wait,500 front; st "st hook on"
echo "== Ctrl+Esc stays Windows"; $I act,"MT full" wait,300 key,17,27 wait,1500 front shot,tests/st/ctrl.png,0,0,2560,1440,0.25; st "st dock"; $I key,27 wait,600 front
echo "== Win+E style combo not ours: Win+R"; $I act,"MT full" key,91,82 wait,900 front key,27 wait,300; st "st dock"
echo "== Win+S stays Windows search"; $I key,91,83 wait,1500 front; st "st dock"; $I key,27 wait,600
tail -5 build/all/macshell.log
