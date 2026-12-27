cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe; O=tests/st/c; mkdir -p $O
pos(){ st bars | grep "$1" | head -${2:-1} | tail -1 | grep -o '[0-9]*,[0-9]*$'; }
../Program/MacShell.exe --quit; sleep 2
restore(){ $I ku,18 ku,91; powershell -NoProfile -Command "Get-Process tr,w,full -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/all/MacShell.exe --only bar,dock,tray,gaps,cc,mission,switch,icons,start,mini,look,spot,pad,notes,spotify,discord,telegram & sleep 10
C(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/cur.ps1; }; R(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/kids.ps1 | grep "TOP\|Widget_Host\|RenderWidget" | sed 's/.*\] //'; }; tests/st/tr/tr.exe & sleep 4
echo "== Windows key from the chats back to the game"; tests/st/tr/full.exe & sleep 2; $I act,"MT game" wait,1500 front safe key,91 wait,1500; st tgw; P=$(st tgw | grep -o '[0-9]*,[0-9]*$'); $I click,$P wait,300; C; $I wait,1200 front; st tgw; $I key,91 wait,900 front; st tgw; sleep 32
T(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/toast/send.ps1 $1; }; echo "a row of five"; T 5; sleep 3; st bn; sleep 6; st bn; $I shot,$O/row.png,2050,20,510,300,1; set -- $(st bn | grep -o 'upper [0-9,]*' | tr -c '0-9\n' ' '); if [ -n "$4" ]; then $I click,$((($1+$3)/2)),$(($4-26)) wait,300; C; fi; for k in 1 2 3 4 5; do st bn; sleep 4; done; echo "after a pause again"; sleep 15; T plain; sleep 2; st bn; T clear
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -6 | cut -c1-250
