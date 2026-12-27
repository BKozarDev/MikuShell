cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe; O=tests/st/c; mkdir -p $O
pos(){ st bars | grep "$1" | head -${2:-1} | tail -1 | grep -o '[0-9]*,[0-9]*$'; }
../Program/MacShell.exe --quit; sleep 2
restore(){ $I ku,18 ku,91; powershell -NoProfile -Command "Get-Process tr,w,full -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/all/MacShell.exe --only bar,dock,tray,gaps,cc,mission,switch,icons,start,mini,look,spot,pad,notes,spotify,discord,telegram & sleep 10
C(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/cur.ps1; }; R(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/kids.ps1 | grep "TOP\|Widget_Host\|RenderWidget" | sed 's/.*\] //'; }; tests/st/tr/tr.exe & sleep 4
sleep 8; for g in 1 2 3; do echo "== round $g"; tests/st/tr/full.exe & sleep 3; $I act,"MT game" wait,1500 front safe key,91 wait,900 front wait,600; st tgw; $I click,2263,1396 wait,1500 front; st tgw; $I key,91 wait,900 front; st tgw; sleep 24; done
T(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/toast/send.ps1 $1; }; echo "a row of three"; T 3; sleep 2; st bn; sleep 6; st bn; T clear
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -3 | cut -c1-250
