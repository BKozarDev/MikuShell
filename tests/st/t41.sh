cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe; O=tests/st/c; mkdir -p $O
pos(){ st bars | grep "$1" | head -${2:-1} | tail -1 | grep -o '[0-9]*,[0-9]*$'; }
../Program/MacShell.exe --quit; sleep 2
restore(){ $I ku,18 ku,91; powershell -NoProfile -Command "Get-Process tr,w,full -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; build/all/MacShell.exe --quit; sleep 2; rm -f build/all/discord.dat; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
cp app/discord.dat build/all/; build/all/MacShell.exe --only bar,dock,tray,gaps,cc,mission,switch,icons,start,mini,look,spot,pad,notes,spotify,discord,telegram & sleep 10
C(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/cur.ps1; }; R(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/kids.ps1 | grep "TOP\|Widget_Host\|RenderWidget" | sed 's/.*\] //'; }; tests/st/tr/tr.exe & sleep 4
sleep 8; at(){ st dcw | grep -o 'at [0-9]*,[0-9]*' | cut -c4-; }; bot(){ st dcw | sed 's/.*open [A-Z][a-z]* \([0-9,-]*\).*/\1/'; }
echo "== opens at a click"; st dcw; P=$(at); $I click,$P wait,2500 front; st dcw
echo "== text channel: sign-in page"; st dcread; sleep 14; st dcw; R; $I front
echo "== back to the lists"; B=$(st dcback | grep -o 'back [0-9]*,[0-9]*' | cut -c6-); echo "back at $B"; $I click,$B wait,800 front; st dcw
echo "== text again"; st dcread; sleep 3; st dcw; B=$(st dcback | grep -o "back [0-9]*,[0-9]*" | cut -c6-); $I click,$B wait,800; st dcw
echo "== closes at the island"; $I click,$P wait,1200 front; st dcw
echo "== over a game"; tests/st/tr/full.exe & sleep 3; $I act,"MT game" wait,1500 front safe key,91 wait,1500 front; P=$(at); $I click,$P wait,1500 front; st dcw; $I key,91 wait,900 front; st dcw; sleep 24
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -8 | cut -c1-250
