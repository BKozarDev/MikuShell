cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; S="powershell -NoProfile -ExecutionPolicy Bypass -File tests/toast/send.ps1"
../Program/MacShell.exe --quit; sleep 2
restore(){ build/all/MacShell.exe --quit; sleep 2; $S clear; cp tests/st/new.exe build/all/MacShell.exe; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
for v in old new; do echo "== $v"; cp tests/st/$v.exe build/all/MacShell.exe; build/all/MacShell.exe --only bar,notes & sleep 9
for i in 1 2 3 4 5 6; do $S full; sleep 1.2; st toast; $S clear; sleep 2.2; done
echo "- two in a row"; $S 2; sleep 1.2; st toast; sleep 7; st toast; $S clear; sleep 2; grep "notes:" build/all/macshell.log | tail -8 | cut -c1-160
build/all/MacShell.exe --quit; sleep 3; done
