cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe; O=tests/st/c; mkdir -p $O
pos(){ st bars | grep "$1" | head -${2:-1} | tail -1 | grep -o '[0-9]*,[0-9]*$'; }
../Program/MacShell.exe --quit; sleep 2
restore(){ $I ku,18 ku,91; powershell -NoProfile -Command "Get-Process tr,w,full -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/all/MacShell.exe --only bar,dock,tray,gaps,cc,mission,switch,icons,start,mini,look,spot,pad,notes,spotify,discord,telegram & sleep 10
echo "== bars"; st bars | sed 's/window .*[^A-Za-z_].*/window ok/'; st res
$I shot,$O/bar1.png,1500,0,1060,32,1 shot,$O/bar2.png,2560,0,1920,32,1 shot,$O/isl.png,0,1300,2560,140,0.6
echo "== windows under the bar"; tests/st/tr/tr.exe & sleep 4; tests/st/wl.exe | grep '^tr '; sleep 8; echo "-- without the whole one"; tests/st/wl.exe | grep '^tr '; st bars | grep '^bar'
echo "== second bar follows"; $I act,"MT capt" wait,600; st bars | grep '^bar'; $I act,"MT frameless" wait,600; st bars | grep '^bar'
echo "== alt+tab"; $I act,"MT frameless" wait,400 act,"MT capt" wait,500 front safe; f(){ $I wait,500 front; }
echo "quick: other window, no panel"; $I safe kd,18 key,9 ku,18; f; $I safe kd,18 key,9 ku,18; f
echo "slow"; $I safe kd,18 key,9 wait,450; st sw; $I shot,$O/sw.png,640,480,1280,480,1 key,9 wait,150; st sw; $I key,37 wait,150; st sw; $I shot,$O/sw2.png,640,480,1280,480,1 key,27 wait,200; st sw; $I ku,18; f; st sw
echo "shift"; $I safe kd,18 kd,16 key,9 ku,16 wait,400; st sw; $I key,27 ku,18; f
echo "release after choosing"; $I safe kd,18 key,9 wait,300 key,9 wait,200 ku,18; f; $I act,"MT capt"; f
echo "== win+tab"; $I safe kd,91 key,9 ku,91 wait,900; st "hang 0"; $I front shot,$O/wt.png,0,0,2560,1440,0.4 key,27 wait,700; f
echo 'stuck keys'; powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/keys.ps1
echo "== arrow"; $I click,$(pos chevron) wait,700; st bars | grep -c hidden; T=$(pos 'tr.exe'); echo "tr at $T"
echo "== clicks"; $I click,$T wait,700 rclick,$T wait,900 shot,$O/menu.png,1500,0,1060,120,1 key,27 wait,400; cat tests/st/tr/tr.txt
echo "== network"; $I click,$(pos Network) wait,1200; $I key,27 wait,500 
echo "== corners"; $I act,"MT capt" wait,500 front safe key,91,37 wait,900 key,27 wait,500 move,1280,900 wait,200
for c in "tl 0,28" "bl 0,1330" "tr 1250,28" "br 1250,1330"; do set -- $c; $I shot,$O/snap-$1.png,$2,40,40,8; done; tests/st/wl.exe | grep '^tr '
$I act,"MT frameless" wait,300; st res; tail -5 build/all/macshell.log
echo "== cards"; st "tgcard 1"; $I wait,1200 shot,$O/card1.png,2150,20,410,220,1; sleep 6; $I shot,$O/card2.png,2150,20,410,220,1
echo "== genie"; $I act,"MT capt" wait,500 front safe key,91,40 wait,900 key,91,40 wait,1200; tests/st/wl.exe | grep '^tr '; st res; $I act,"MT capt" wait,1000 front
echo "== overlays"; for u in spot pad mission; do st "ui $u"; $I wait,1000 front key,27 wait,900 front; done; $I safe key,91 wait,900 front key,27 wait,600 front
echo "== over a game"; tests/st/tr/full.exe & sleep 3; $I act,"MT game" wait,900 front; st tgw; $I front safe key,91 wait,1200 front; st tgw; P=$(st tgw | grep -o '[0-9]*,[0-9]*$')
echo "island clicked"; $I click,$P wait,1500 front; st tgw; sleep 4; $I front; st tgw; $I shot,$O/game1.png,1500,600,1060,840,0.8
W=$(tests/st/wl.exe | grep "Чаты Telegram" | head -1); echo "$W" | cut -c60-120
echo "chat clicked"; $I click,2000,1000 wait,1500 front; st tgw; echo "game clicked"; $I click,300,500 wait,700 front; st tgw; $I shot,$O/game2.png,0,0,2560,1440,0.3
echo "menu again: chats stay away"; $I front safe key,91 wait,1200; st tgw; $I key,27 wait,900 front; st tgw
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -12 | cut -c1-250
echo "== Windows key from the chats back to the game"; tests/st/tr/full.exe & sleep 2; $I act,"MT game" wait,800 safe key,91 wait,1200; P=$(st tgw | grep -o '[0-9]*,[0-9]*$'); $I click,$P wait,1500 front; st tgw; $I key,91 wait,900 front; st tgw
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -12 | cut -c1-250
echo "== stretching the chats"; P=$(st tgw | grep -o '[0-9]*,[0-9]*$'); $I click,$P wait,1500; R(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/kids.ps1 | grep "TOP\|Widget_Host\|RenderWidget" | sed 's/.*\] //'; }; R | tee $O/r1.txt; set -- $(powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/kids.ps1 | grep "vis True" | grep TOP | grep -o '[0-9]*,[0-9]*,[0-9]*,[0-9]*' | tail -1 | tr ',' ' '); X=$(($1-4)); Y=$(($2-4)); $I move,$X,$Y wait,200 down,$X,$Y wait,100 glide,$X,$Y,$((X-560)),$((Y-150)) wait,200 up,$((X-560)),$((Y-150)) wait,900; echo "after the pull"; R; $I shot,$O/size1.png,$((X-600)),$((Y-200)),1100,900,0.6; $I click,$P wait,600 click,$P wait,1200; echo "closed and opened"; R; $I click,$P wait,500
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -5 | cut -c1-250
echo "== cards and window buttons"; T(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/toast/send.ps1 $1; }; T plain; sleep 2; st bn; sleep 7; $I act,"MT capt" wait,300; tests/st/wl.exe | grep "^tr "; tests/st/tr/full.exe & sleep 1; kill $! 2>/dev/null
echo "a row of five"; T 5; sleep 3; st bn; sleep 6; st bn; $I shot,$O/row.png,2050,20,510,300,1; R1=$(st bn | grep -o 'upper [0-9,]*' | tr -c '0-9\n' ' '); set -- $R1; if [ -n "$4" ]; then $I click,$((($1+$3)/2)),$(($4-26)) wait,700; fi; st bn; sleep 7; st bn; sleep 8; st bn; echo "after a pause again"; sleep 25; T plain; sleep 2; st bn; T clear
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -5 | cut -c1-250
