cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe; O=tests/st/c; mkdir -p $O
pos(){ st bars | grep "$1" | head -${2:-1} | tail -1 | grep -o '[0-9]*,[0-9]*$'; }
../Program/MacShell.exe --quit; sleep 2
restore(){ $I ku,18 ku,91; powershell -NoProfile -Command "Get-Process tr,w -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; build/all/MacShell.exe --quit; sleep 2; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
build/all/MacShell.exe --only bar,dock,tray,gaps,cc,mission,switch,icons,start,spotify,discord & sleep 10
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
echo "stuck keys"; powershell -NoProfile -Command 'Add-Type -Name K -Namespace N -MemberDefinition "[DllImport(\"user32.dll\")] public static extern short GetAsyncKeyState(int k);"; foreach($k in 9,16,17,18,91){ if([N.K]::GetAsyncKeyState($k) -lt 0){"STUCK $k"} }; "checked"'
echo "== arrow"; $I click,$(pos chevron) wait,700; st bars | grep -c hidden; T=$(pos 'tr.exe'); echo "tr at $T"
echo "== clicks"; $I click,$T wait,700 rclick,$T wait,900 shot,$O/menu.png,1500,0,1060,120,1 key,27 wait,400; cat tests/st/tr/tr.txt
echo "== network"; $I click,$(pos Network) wait,1200; $I key,27 wait,500 
echo "== corners"; $I act,"MT capt" wait,500 front safe key,91,37 wait,900 key,27 wait,500 move,1280,900 wait,200
for c in "tl 0,28" "bl 0,1330" "tr 1250,28" "br 1250,1330"; do set -- $c; $I shot,$O/snap-$1.png,$2,40,40,8; done; tests/st/wl.exe | grep '^tr '
$I act,"MT frameless" wait,300; st res; tail -5 build/all/macshell.log
