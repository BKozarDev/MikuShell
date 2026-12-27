# pictures of every panel, both themes, for the design review; own windows only. Usage: t32.sh <folder>
cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe; O=$1; mkdir -p $O
pos(){ st bars | grep "$1" | head -1 | grep -o '[0-9]*,[0-9]*$'; }
../Program/MacShell.exe --quit; sleep 2
restore(){ cp build/all/settings.keep build/all/settings.json; $I ku,18 ku,91; powershell -NoProfile -Command "Get-Process tr -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
cp build/all/settings.json build/all/settings.keep
for T in dark light; do echo "== $T"
sed "s/\"theme\": \"[a-z]*\"/\"theme\": \"$T\"/" build/all/settings.keep > build/all/settings.json
build/all/MacShell.exe --only bar,dock,tray,gaps,cc,spot,pad,mission,spaces,switch,icons,start,spotify,discord,telegram & sleep 9
tests/st/tr/tr.exe back & sleep 12; $I act,"MT capt" wait,600 front
$I move,1280,700 wait,300 shot,$O/$T-bar.png,0,0,2560,36,1 shot,$O/$T-dock.png,300,1280,1960,160,1
$I safe kd,18 key,9 wait,600; $I shot,$O/$T-alttab.png,880,560,800,320,1 key,27 ku,18 wait,400
$I act,"MT capt" wait,300 front safe key,91 wait,900 shot,$O/$T-menu.png,820,540,920,900,1 key,27 wait,500
$I front; st "ui spot"; $I wait,700 shot,$O/$T-search.png,880,200,800,560,1 key,27 wait,500
st "ui pad"; $I wait,1300 shot,$O/$T-launchpad.png,0,0,2560,1440,0.6 key,27 wait,900
st "ui mission"; $I wait,900 shot,$O/$T-overview.png,0,0,2560,1440,0.6 key,27 wait,900
$I click,$(pos Centre) wait,900 shot,$O/$T-centre.png,2120,0,440,700,1 key,27 wait,500
$I click,$(pos App) wait,700 shot,$O/$T-appmenu.png,0,0,460,460,1 key,27 wait,500
$I click,2240,1396 wait,5000 shot,$O/$T-telegram.png,1960,640,600,800,1 click,2240,1396 wait,500; tests/st/wl.exe | grep -c "Telegram"
build/all/MacShell.exe --quit; powershell -NoProfile -Command "Get-Process tr -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; sleep 2; done
cp build/all/settings.keep build/all/settings.json; grep -c ERROR build/all/macshell.log
