cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe
T=$(tasklist 2>/dev/null | grep -ci taskmgr)
../Program/MacShell.exe --quit; sleep 2
restore(){ build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/all/MacShell.exe --only bar,dock,start,pad & sleep 9
tests/st/f.exe 45 & sleep 2; $I move,1280,500 act,"MT full" wait,800 front; st "st hook off"
echo "== lost press replaced"; $I key,91 wait,1500 front shot,tests/st/lost.png,0,0,2560,1440,0.5; st "st dock"; $I key,27 wait,700 front; st "st dock"
echo "== again"; $I key,91 wait,900 front key,27 wait,600 front
echo "== hook on, normal"; st "st hook on"; $I key,91 wait,600 front key,91 wait,500 front
echo "== Ctrl+Esc"; $I key,17,27 wait,1500 front; st "st dock"; $I key,27 wait,700 front
echo "== after Ctrl+Esc a lost press"; st "st hook off"; $I key,91 wait,1500 front; st "st dock"; $I key,27 wait,600; st "st hook on"
if [ "$T" = 0 ]; then echo "== elevated Task Manager"; explorer.exe "C:\\Windows\\System32\\Taskmgr.exe"; sleep 4; $I front key,91 wait,1500 front; st "st dock"; $I key,27 wait,600 front; powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/sc.ps1; sleep 1; tasklist | grep -ci taskmgr; fi
tail -3 build/all/macshell.log
