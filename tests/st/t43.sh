cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe
../Program/MacShell.exe --quit; sleep 2
restore(){ $I up ku,91; build/all/MacShell.exe --quit; sleep 2; rm -f build/all/settings.json build/all/settings.json.bak build/all/tray.txt build/all/discord.dat; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
sed 's/"hide": false/"hide": true/; s/"cursors": true/"cursors": false/; s/"wins": true/"wins": false/; s/"stage": true/"stage": false/' app/settings.json > build/all/settings.json; grep -q '"menu"' build/all/settings.json || sed -i '1s/$/\n  "menu": true,/' build/all/settings.json
build/all/MacShell.exe & sleep 14
echo "== icons"; st trays; C=$(st bars | grep chevron | head -1 | grep -o '[0-9]*,[0-9]*$'); echo "arrow $C"; CX=${C%,*}; CY=${C#*,}
S=$(st trays | grep '^shown' | head -1); ID=$(echo $S | grep -o 'id[0-9]*'); P=$(echo $S | grep -o '[0-9]*,[0-9]*$'); echo "== pull $ID out of the bar"
$I move,$P wait,200 down wait,120 glide,$P,$((CX-14)),$CY wait,300 up wait,900; st trays
P=$(st trays | grep "$ID " | grep -o '[0-9]*,[0-9]*$'); C=$(st bars | grep chevron | head -1 | grep -o '[0-9]*,[0-9]*$'); CX=${C%,*}; echo "== and back, from $P"
[ -n "$P" ] && $I move,$P wait,200 down wait,120 glide,$P,$((CX+20)),$CY wait,300 up wait,900; st trays
echo "== Dock comes, chats open"; $I move,1280,1200 wait,900 move,1280,1439 wait,1200; st "st dock"; P=$(st tgw | grep -o 'at [0-9]*,[0-9]*' | cut -c4-); $I click,$P wait,1800 front; st tgw
echo "== mouse far up for 3 s"; $I glide,$P,1280,300 wait,3000; st tgw; st "st dock"
echo "== mouse over the chats, then up again"; $I move,$P wait,500 move,1280,300 wait,1500; st tgw
echo "== click at the bar: both go"; $I click,$C wait,1500 move,1280,300 wait,1500 front; st tgw; st "st dock"
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -6 | cut -c1-250
